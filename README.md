# ClockIt!

ClockIt! is a native Windows desktop time clock for a shared workstation or tablet. Employees enter their PIN to open their clock-in screen, then tap the green **Clock In** or red **Clock Out** button. After confirming the punch, the app shows the fishbowl. Clocking in adds the employee's fish, and clocking out plays a random departure from the seasonal rotation, which includes the UFO, rocket, and octopus year-round. Tap the screen to return to the PIN pad.

## Run ClockIt!

Download the Windows executable from [Releases](../../releases) and open it. On first launch, the person setting up the workstation creates a private four-digit supervisor PIN. Enter that PIN on the main PIN pad to clock in or out as Supervisor. The **Supervisor menu** button on that screen opens timesheets and settings. The gear in the bottom-right corner of the PIN pad also opens the menu after PIN verification.

Select an employee in the supervisor panel to see their clock status, current-week hours, and shift history. The Monday–Sunday total includes time worked on open shifts and deducts unpaid breaks. The panel also lets you add, correct, or delete shifts. **Weekly export** previews completed shifts and employee totals, flags open shifts, and lets you save a PDF.

Choose **Back up time records** in the supervisor panel to save a verified copy of employee and shift records, including open shifts. The save dialog starts in the local ClockIt backups folder and lets you choose another destination.

Select **Set supervisor name** in the supervisor panel to show the supervisor's name on their clock screen and payroll reports. Existing shifts and the supervisor PIN stay with the same account.

To remove a former employee, select their name in the supervisor panel and choose **Remove employee**. Their PIN stops working, while their inactive record and shifts remain available for payroll. Choose **Restore employee** to reactivate them. Close any open shift before removing an employee.

To email the PDF report, open **Payroll email** and configure the Gmail sender, Google app password, and payroll recipient. You can test delivery with an attachment-free message before sending the real report.

The large punch buttons and built-in keyboards support tablet use. After ten seconds of inactivity, the live clock and fishbowl appear. The bowl shows one fish per clocked-in person and switches between Christmas, spring flowers, summer beach, and fall leaves and pumpkins. The Christmas bowl appears from November 28 through the end of February. Tap the screen to return to the PIN pad.

## Update ClockIt!

ClockIt checks for updates when it starts. If an update is available, select **Install and restart** and enter the supervisor PIN to approve it. You can also select **Check for updates** in the supervisor panel. Before replacing the executable, ClockIt verifies the download and saves a verified copy of the previous executable and punch records under `%LOCALAPPDATA%\ClockItUpdateRecovery`. The update uses the same live records. If the new app fails to start, ClockIt attempts to restart the previous executable.

## Build from source

On Windows, run the build script from PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

The build uses the Windows .NET Framework compiler and produces `ClockIt!.exe` in the repository directory.

ClockIt! stores local employee records and settings in `%LOCALAPPDATA%\WorkTimeClock` under the Windows account running the app. The source repository and release download do not include those records.
