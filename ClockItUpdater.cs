using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class ClockItUpdater
{
    private const string Repository = "ckent455-wq/ClockIt";
    private const string LatestRelease = "https://api.github.com/repos/" + Repository + "/releases/latest";
    private const string ExecutableName = "ClockIt.exe";
    private const int MaximumDownloadSize = 25 * 1024 * 1024;
    private const string StartupEventVariable = "CLOCKIT_UPDATE_READY";

    internal sealed class Update
    {
        public Version Version;
        public Uri Download;
        public string Hash;
        public string InstalledHash;
        public int Size;

        public string VersionName { get { return "v" + Version.ToString(3); } }
    }

    public static async Task<Update> CheckAsync(string installedPath, Version installedVersion)
    {
        string installedHash = HashFile(installedPath);
        using (var client = NewClient())
        {
            string json = await client.GetStringAsync(LatestRelease).ConfigureAwait(false);
            return ReadUpdate(json, installedHash, installedVersion);
        }
    }

    private static Update ReadUpdate(string json, string installedHash, Version installedVersion)
    {
        var release = new JavaScriptSerializer().Deserialize<Release>(json);
        Version available;
        if (release == null || release.draft || release.prerelease ||
            !Regex.IsMatch(release.tag_name ?? "", @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(release.tag_name.Substring(1) + ".0", out available))
            throw new IOException("GitHub did not return a stable ClockIt release.");

        if (available < installedVersion) return null;
        string expectedUrl = "https://github.com/" + Repository + "/releases/download/" + release.tag_name + "/" + ExecutableName;
        Asset asset = (release.assets ?? new Asset[0]).SingleOrDefault(item => item.name == ExecutableName);
        if (asset == null || asset.state != "uploaded" || asset.browser_download_url != expectedUrl ||
            asset.size <= 0 || asset.size > MaximumDownloadSize ||
            !Regex.IsMatch(asset.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new IOException("The latest release has no verifiable ClockIt executable.");

        string hash = asset.digest.Substring("sha256:".Length).ToLowerInvariant();
        if (hash == installedHash) return null;
        return new Update { Version = available, Download = new Uri(expectedUrl), Hash = hash, InstalledHash = installedHash, Size = asset.size };
    }

    public static async Task InstallAsync(Update update, string installedPath, string recordsPath)
    {
        string id = Guid.NewGuid().ToString("N");
        string stage = installedPath + "." + id + ".update";
        bool handedOff = false;
        try
        {
            byte[] content;
            using (var client = NewClient())
                content = await DownloadAsync(client, update.Download).ConfigureAwait(false);
            using (var sha256 = SHA256.Create())
            {
                if (content.Length != update.Size || Hex(sha256.ComputeHash(content)) != update.Hash)
                    throw new IOException("The download did not match GitHub's checksum. Try checking for updates again.");
            }

            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content, 0, content.Length);
                stream.Flush(true);
            }

            using (var process = Process.GetCurrentProcess())
            using (var worker = Process.Start(CreateInstaller(stage, installedPath, update, process.Id, recordsPath, id)))
            {
                if (worker == null) throw new IOException("Windows could not start the ClockIt updater.");
                handedOff = true;
            }
        }
        finally
        {
            if (!handedOff && File.Exists(stage)) File.Delete(stage);
        }
    }

    public static void AcknowledgeStartup()
    {
        Guid id;
        if (!Guid.TryParseExact(Environment.GetEnvironmentVariable(StartupEventVariable), "N", out id)) return;
        Environment.SetEnvironmentVariable(StartupEventVariable, null);
        try
        {
            using (var ready = System.Threading.EventWaitHandle.OpenExisting(@"Local\ClockIt.UpdateReady." + id.ToString("N")))
                ready.Set();
        }
        catch (System.Threading.WaitHandleCannotBeOpenedException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static async Task<byte[]> DownloadAsync(HttpClient client, Uri url)
    {
        for (int hop = 0; hop < 5; hop++)
        {
            using (HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false))
            {
                int status = (int)response.StatusCode;
                if (status < 300 || status >= 400)
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }

                if (response.Headers.Location == null ||
                    !Uri.TryCreate(url, response.Headers.Location, out url) || url.Scheme != Uri.UriSchemeHttps)
                    throw new IOException("GitHub returned an invalid download redirect.");
            }
        }
        throw new IOException("GitHub returned too many download redirects.");
    }

    private static HttpClient NewClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, SslProtocols = SslProtocols.Tls12 })
        {
            Timeout = TimeSpan.FromSeconds(25),
            MaxResponseContentBufferSize = MaximumDownloadSize
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ClockIt-Updater/1.0");
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        return client;
    }

    private static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha256 = SHA256.Create())
            return Hex(sha256.ComputeHash(stream));
    }

    private static string Hex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }

    private static ProcessStartInfo CreateInstaller(string stage, string installedPath, Update update, int parentId,
        string recordsPath, string id)
    {
        string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(powershell,
            "-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(InstallScript)))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(installedPath)
        };
        start.EnvironmentVariables["CLOCKIT_UPDATE_STAGE"] = stage;
        start.EnvironmentVariables["CLOCKIT_UPDATE_TARGET"] = installedPath;
        start.EnvironmentVariables["CLOCKIT_UPDATE_HASH"] = update.Hash;
        start.EnvironmentVariables["CLOCKIT_UPDATE_OLD_HASH"] = update.InstalledHash;
        start.EnvironmentVariables["CLOCKIT_UPDATE_PARENT"] = parentId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.EnvironmentVariables["CLOCKIT_UPDATE_RECORDS"] = recordsPath;
        start.EnvironmentVariables["CLOCKIT_UPDATE_EXPECT_RECORDS"] = File.Exists(recordsPath) ? "1" : "0";
        start.EnvironmentVariables["CLOCKIT_UPDATE_ID"] = id;
        start.EnvironmentVariables["CLOCKIT_UPDATE_RECOVERY"] = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClockItUpdateRecovery", id);
        return start;
    }

    private const string InstallScript = @"
$ErrorActionPreference = 'Stop'
$stage = $env:CLOCKIT_UPDATE_STAGE
$target = $env:CLOCKIT_UPDATE_TARGET
$recovery = $env:CLOCKIT_UPDATE_RECOVERY
$backup = Join-Path $recovery 'ClockIt.exe'
$log = Join-Path $recovery 'update.log'
$parent = Get-Process -Id ([int]$env:CLOCKIT_UPDATE_PARENT) -ErrorAction SilentlyContinue
$parentExited = !$parent
$replacementStarted = $false
$candidate = $null
$ready = $null

function Write-UpdateLog($message) {
    try { Add-Content -LiteralPath $log -Value ([DateTime]::UtcNow.ToString('o') + ' ' + $message) }
    catch { }
}

function Assert-Hash($file, $hash, $message) {
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash -ne $hash) { throw $message }
}

function Move-Executable($from, $to) {
    # Same-directory rename with replacement leaves the current path intact if the move is rejected.
    if (![ClockItFileMove]::MoveFileEx($from, $to, 9)) {
        $code = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
        throw [ComponentModel.Win32Exception]::new($code)
    }
}

try {
    [void][IO.Directory]::CreateDirectory($recovery)
    Write-UpdateLog 'Preparing ClockIt update.'
    if ($parent) { $parentExited = $parent.WaitForExit(60000) }
    if (!$parentExited) { throw 'ClockIt did not close in time.' }

    Assert-Hash $stage $env:CLOCKIT_UPDATE_HASH 'The staged update failed its checksum.'
    Assert-Hash $target $env:CLOCKIT_UPDATE_OLD_HASH 'The installed program changed while the update was being prepared.'
    [IO.File]::Copy($target, $backup)
    Assert-Hash $backup $env:CLOCKIT_UPDATE_OLD_HASH 'The recovery executable failed its checksum.'
    $records = $env:CLOCKIT_UPDATE_RECORDS
    if (Test-Path -LiteralPath $records -PathType Leaf) {
        $recordsBackup = Join-Path $recovery 'time-records.xml'
        $recordsHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $records).Hash
        [IO.File]::Copy($records, $recordsBackup)
        Assert-Hash $recordsBackup $recordsHash 'The punch-record backup failed its checksum.'
        Write-UpdateLog 'Verified punch-record backup.'
    }
    elseif ($env:CLOCKIT_UPDATE_EXPECT_RECORDS -eq '1') { throw 'The punch records could not be found for backup.' }

    Add-Type @'
using System.Runtime.InteropServices;
public static class ClockItFileMove {
    [DllImport(""kernel32.dll"", CharSet=CharSet.Unicode, SetLastError=true)]
    public static extern bool MoveFileEx(string existing, string replacement, int flags);
}
'@
    $ready = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::ManualReset,
        ('Local\ClockIt.UpdateReady.' + $env:CLOCKIT_UPDATE_ID))
    $env:CLOCKIT_UPDATE_READY = $env:CLOCKIT_UPDATE_ID
    Assert-Hash $target $env:CLOCKIT_UPDATE_OLD_HASH 'The installed program changed after backup.'
    if ($recordsHash) { Assert-Hash $records $recordsHash 'The punch records changed after backup.' }
    $replacementStarted = $true
    Move-Executable $stage $target
    Assert-Hash $target $env:CLOCKIT_UPDATE_HASH 'The installed update failed its checksum.'
    if ($recordsHash) { Assert-Hash $records $recordsHash 'The punch records changed during installation.' }
    $candidate = Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (!$candidate.HasExited -and !$ready.WaitOne(250) -and [DateTime]::UtcNow -lt $deadline) { }
    if (!$ready.WaitOne(0) -or $candidate.HasExited) { throw 'The updated ClockIt did not finish starting.' }
    Write-UpdateLog 'Updated ClockIt confirmed startup.'
} catch {
    $failure = $_.Exception.Message
    Write-UpdateLog ('Update failed: ' + $failure)
    $restart = $null
    if ($parentExited) {
        try {
            if ($candidate -and !$candidate.HasExited) {
                $candidate.Kill()
                if (!$candidate.WaitForExit(5000)) { throw 'The updated process did not close for recovery.' }
            }
            if ($replacementStarted) {
                Assert-Hash $backup $env:CLOCKIT_UPDATE_OLD_HASH 'The recovery executable failed its checksum.'
                try {
                    $restore = $stage + '.restore'
                    if (Test-Path -LiteralPath $target) {
                        $currentHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $target).Hash
                        if ($currentHash -ne $env:CLOCKIT_UPDATE_HASH -and $currentHash -ne $env:CLOCKIT_UPDATE_OLD_HASH) {
                            throw 'The installed file was changed by another process.'
                        }
                    }
                    if (!(Test-Path -LiteralPath $target) -or $currentHash -ne $env:CLOCKIT_UPDATE_OLD_HASH) {
                        [IO.File]::Copy($backup, $restore)
                        Move-Executable $restore $target
                    }
                    Assert-Hash $target $env:CLOCKIT_UPDATE_OLD_HASH 'The restored executable failed its checksum.'
                    $restart = $target
                } catch {
                    Write-UpdateLog ('Could not restore the original path: ' + $_.Exception.Message)
                    $restart = $backup
                }
            } elseif (Test-Path -LiteralPath $target -PathType Leaf) {
                Assert-Hash $target $env:CLOCKIT_UPDATE_OLD_HASH 'The unchanged executable could not be verified.'
                $restart = $target
            }
            if ($restart) {
                $env:CLOCKIT_UPDATE_READY = $null
                $env:CLOCKIT_SKIP_STARTUP_UPDATE = '1'
                Start-Process -FilePath $restart -WorkingDirectory ([IO.Path]::GetDirectoryName($restart))
                Write-UpdateLog ('Restarted the previous ClockIt from ' + $restart)
            }
        } catch {
            Write-UpdateLog ('Automatic recovery failed: ' + $_.Exception.Message)
            $restart = $null
        }
    }
    Add-Type -AssemblyName System.Windows.Forms
    $status = if ($restart) { 'Opened the previous ClockIt.' } else { 'Automatic restart could not be confirmed.' }
    [void][Windows.Forms.MessageBox]::Show(('Could not install the ClockIt update. ' + $failure +
        ' ' + $status + ' Recovery details: ' + $recovery), 'ClockIt!')
} finally {
    if ($ready) { $ready.Dispose() }
    Remove-Item -LiteralPath $stage -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath ($stage + '.restore') -ErrorAction SilentlyContinue
}
";

    private sealed class Release
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public Asset[] assets { get; set; }
    }

    private sealed class Asset
    {
        public string name { get; set; }
        public string state { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
    }
}
