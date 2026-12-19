using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows.Forms;

internal sealed class FishbowlClock : Button
{
    private static readonly Color DeepBlue = Color.FromArgb(10, 30, 45);
    private enum Season { Winter, Spring, Summer, Fall }
    private enum ClockOutAnimation { Caught, Floats, Eaten, Ufo, Rocket, Octopus, CandyCane, Present, MaskedDiver }
    private const float UfoBeamStart = 0.25f;
    private const float RocketLaunch = 0.55f;
    // Keep night-only choices together at the end, starting with Stumble.
    private enum ElfAnimation { Briefcase, SnowmanMixUp, RunawayPresent, SledWipeout, BlastOff, FeedFish, Stumble, Twerk }
    private const float MaskedDiverImpact = 0.47f;
    private const float WinterArrivalDuration = 6.8f;
    private const float WinterGiftRelease = 1.42f;
    private const float WinterGiftLands = 4.08f;
    private const float WinterFishReveal = 4.52f;
    private const float WinterGiftFloor = 474;
    private const float ElfCrossingTime = 5.8f;
    private const float ElfWaveTime = 1.8f;
    private const float ElfDanceTime = 4.4f;
    private const float ElfWalkDuration = ElfCrossingTime + ElfWaveTime;
    private const float ElfStumbleDuration = 8.8f;
    private const float SnowmanMixUpDuration = 10.6f;
    private const float RunawayPresentDuration = 7.1f;
    private const float SledWipeoutDuration = 7.4f;
    private const float ElfFeedingDuration = 9.7f;
    private const float ElfBlastOffDuration = 5.2f;
    private const float ElfBlastOffLaunch = 3.04f;
    private const float ElfFirstToss = 2.24f;
    private const float ElfServingTime = 1.55f;
    private const float SnowmanX = 455;
    private const float SnowmanFloor = 474;
    private static readonly PointF[] StaggerSteps =
    {
        new PointF(0, 0), new PointF(0.17f, 0.08f), new PointF(0.34f, 0.39f),
        new PointF(0.54f, 0.43f), new PointF(0.66f, 0.69f), new PointF(0.79f, 0.71f),
        new PointF(0.93f, 0.97f), new PointF(1, 1)
    };

    private static readonly Color[] WaterTops =
    {
        Color.FromArgb(43, 103, 151), Color.FromArgb(42, 122, 103),
        Color.FromArgb(27, 137, 160), Color.FromArgb(128, 87, 73)
    };
    private static readonly Color[] WaterBottoms =
    {
        Color.FromArgb(15, 42, 78), Color.FromArgb(15, 61, 72),
        Color.FromArgb(12, 62, 103), Color.FromArgb(55, 37, 56)
    };
    private static readonly Color[] FloorColors =
    {
        Color.FromArgb(156, 185, 210), Color.FromArgb(67, 125, 106),
        Color.FromArgb(194, 157, 103), Color.FromArgb(133, 79, 62)
    };
    private static readonly Color[] PetalColors =
    {
        Color.FromArgb(244, 136, 187), Color.FromArgb(174, 157, 245), Color.FromArgb(255, 184, 146)
    };
    private static readonly Color[] LeafColors =
    {
        Color.FromArgb(245, 152, 64), Color.FromArgb(224, 98, 72), Color.FromArgb(239, 193, 105)
    };
    private static readonly Color[] FishColors =
    {
        Color.FromArgb(255, 175, 76), Color.FromArgb(111, 207, 231), Color.FromArgb(243, 129, 165),
        Color.FromArgb(153, 232, 92), Color.FromArgb(255, 208, 94), Color.FromArgb(167, 153, 250),
        Color.FromArgb(248, 116, 106), Color.FromArgb(90, 226, 189)
    };
    private static readonly Color[] FishMarkings =
    {
        Color.FromArgb(255, 232, 171), Color.FromArgb(189, 241, 247), Color.FromArgb(123, 55, 125),
        Color.FromArgb(222, 250, 174), Color.FromArgb(255, 241, 182), Color.FromArgb(119, 70, 175),
        Color.FromArgb(255, 208, 188), Color.FromArgb(176, 255, 232)
    };
    private int[] fish = new int[0];
    private int supervisorFish = -1;
    private readonly Random costumeRandom = new Random();
    private readonly Random sceneryRandom = new Random();
    private readonly Dictionary<int, bool> costumes = new Dictionary<int, bool>();
    private float nextElfWalk = -1;
    private bool elfWalksRight;
    private bool elfNightHours;
    private ElfAnimation? elfAnimation;
    private int transitionFish = -1;
    private bool leaving;
    private ClockOutAnimation clockOutAnimation;
    private readonly Stopwatch transition = new Stopwatch();
    private float transitionStart;
    private readonly SoundPlayer sharkCue;
    private readonly SoundPlayer sleighCue;
    private readonly SoundPlayer ufoCue;
    private SoundPlayer activeCue;
    private bool ufoCuePlayed;
    private readonly string renderErrorLogPath;
    private DateTime retryRenderAt;
    private DateTime lastRenderErrorLogAt;

    public void SetFish(IEnumerable<int> employeeIndices)
    {
        fish = employeeIndices.ToArray();
    }

    public void SetSupervisorFish(int employeeIndex)
    {
        supervisorFish = employeeIndex;
    }

    public void BeginPunchAnimation(int employeeIndex, bool isLeaving)
    {
        StopCue();
        ufoCuePlayed = false;

        transitionFish = employeeIndex;
        leaving = isLeaving;
        if (isLeaving)
        {
            int yearRoundCount = (int)ClockOutAnimation.Octopus + 1;
            int seasonalCount = season == Season.Winter ? 2 : season == Season.Fall ? 1 : 0;
            int pick = costumeRandom.Next(yearRoundCount + seasonalCount);
            clockOutAnimation = season == Season.Fall && pick == yearRoundCount
                ? ClockOutAnimation.MaskedDiver : (ClockOutAnimation)pick;
        }
        transitionStart = (float)swimming.Elapsed.TotalSeconds;
        transition.Restart();
        if (leaving && clockOutAnimation == ClockOutAnimation.Eaten)
            PlayCue(sharkCue);
        else if (IsWinterArrival(employeeIndex, isLeaving))
            PlayCue(sleighCue);
        Invalidate();
    }

    private bool IsWinterArrival(int employeeIndex, bool isLeaving)
    {
        return !isLeaving && employeeIndex >= 0 && season == Season.Winter;
    }

    private void PlayCue(SoundPlayer cue)
    {
        try
        {
            cue.Play();
            activeCue = cue;
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
        }
    }

    private void StopCue()
    {
        if (activeCue == null) return;
        try { activeCue.Stop(); }
        catch (Exception error) { Debug.WriteLine(error); }
        finally { activeCue = null; }
    }

    private void PlayUfoCueIfDue(float progress)
    {
        if (ufoCuePlayed || !leaving || clockOutAnimation != ClockOutAnimation.Ufo ||
            progress < UfoBeamStart || progress >= UfoBeamStart + 0.07f) return;
        ufoCuePlayed = true;
        PlayCue(ufoCue);
    }

    private Season season;

    public void SetDate(DateTime localDate)
    {
        elfNightHours = localDate.Hour >= 17;
        Season nextSeason = localDate.Month == 11 && localDate.Day >= 28
            ? Season.Winter : (Season)((localDate.Month % 12) / 3);
        if (nextSeason != season)
        {
            costumes.Clear();
            nextElfWalk = -1;
        }
        season = nextSeason;
    }

    private readonly Stopwatch swimming = new Stopwatch();
    private readonly Timer animation = new Timer { Interval = 33 };

    public FishbowlClock(string renderErrorLogPath = null)
    {
        this.renderErrorLogPath = renderErrorLogPath;
        var assembly = typeof(FishbowlClock).Assembly;
        sharkCue = new SoundPlayer(assembly.GetManifestResourceStream("SharkCue.wav"));
        sleighCue = new SoundPlayer(assembly.GetManifestResourceStream("SleighBells.wav"));
        ufoCue = new SoundPlayer(assembly.GetManifestResourceStream("UfoBeam.wav"));
        ufoCue.LoadAsync();
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque, true);
        animation.Tick += (sender, args) =>
        {
            if (transition.IsRunning) PlayUfoCueIfDue((float)transition.Elapsed.TotalSeconds / 4.5f);
            Invalidate();
        };
    }

    protected override void OnVisibleChanged(EventArgs args)
    {
        base.OnVisibleChanged(args);
        if (Visible)
        {
            costumes.Clear();
            swimming.Start();
            animation.Start();
        }
        else
        {
            animation.Stop();
            swimming.Stop();
            transition.Reset();
            StopCue();
            transitionFish = -1;
        }
    }

    protected override void OnTextChanged(EventArgs args)
    {
        base.OnTextChanged(args);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            animation.Dispose();
            StopCue();
            sharkCue.Stream.Dispose();
            sleighCue.Stream.Dispose();
            ufoCue.Stream.Dispose();
            sharkCue.Dispose();
            sleighCue.Dispose();
            ufoCue.Dispose();
        }
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        DateTime now = DateTime.UtcNow;
        if (now >= retryRenderAt)
        {
            try
            {
                GraphicsState frame = args.Graphics.Save();
                try { DrawScene(args.Graphics, (float)swimming.Elapsed.TotalSeconds); }
                finally { args.Graphics.Restore(frame); }
                return;
            }
            catch (Exception error)
            {
                // WinForms can permanently replace a control with a red X when a paint exception escapes.
                LogRenderError(error, now);
                transition.Reset();
                transitionFish = -1;
                nextElfWalk = -1;
                elfAnimation = null;
                StopCue();
                retryRenderAt = now.AddSeconds(1);
            }
        }

        try
        {
            args.Graphics.Clear(BackColor);
            TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        catch (Exception error)
        {
            LogRenderError(error, now);
        }
    }

    private void LogRenderError(Exception error, DateTime now)
    {
        Debug.WriteLine(error);
        if (string.IsNullOrEmpty(renderErrorLogPath) || now < lastRenderErrorLogAt.AddMinutes(5)) return;
        lastRenderErrorLogAt = now;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(renderErrorLogPath));
            File.AppendAllText(renderErrorLogPath, string.Format(CultureInfo.InvariantCulture,
                "{0:O} | Season {1} | Elf {2} | Punch {3} | Clocked in {4} | Size {5}x{6}{7}{8}{7}{7}",
                now, season, elfAnimation, transitionFish < 0 ? "None" : leaving ? clockOutAnimation.ToString() : "Arrival",
                fish.Length, ClientSize.Width, ClientSize.Height, Environment.NewLine, error));
        }
        catch (Exception logError)
        {
            Debug.WriteLine(logError);
        }
    }

    private void DrawScene(Graphics canvas, float time)
    {
        canvas.Clear(BackColor);
        float scale = Math.Min(ClientSize.Width / 800f, ClientSize.Height / 520f);
        if (scale <= 0) return;

        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        canvas.TranslateTransform((ClientSize.Width - 800 * scale) / 2, (ClientSize.Height - 520 * scale) / 2);
        canvas.ScaleTransform(scale, scale);

        using (var glow = new LinearGradientBrush(new Rectangle(75, 135, 650, 365), WaterBottoms[(int)season], BackColor, 90))
            canvas.FillEllipse(glow, 75, 135, 650, 365);

        using (var color = new SolidBrush(ForeColor))
        using (var alignment = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            canvas.DrawString(Text, Font, color, new RectangleF(0, 8, 800, 120), alignment);
        DrawBowl(canvas, time);
    }

    private void DrawBowl(Graphics canvas, float time)
    {
        bool caught = leaving && clockOutAnimation == ClockOutAnimation.Caught;
        bool supervisorArrival = !leaving && transitionFish >= 0 && transitionFish == supervisorFish;
        bool winterArrival = IsWinterArrival(transitionFish, leaving);
        float transitionDuration = caught ? 6f : winterArrival ? WinterArrivalDuration : 4.5f;
        float elapsed = (float)transition.Elapsed.TotalSeconds;
        bool animating = transitionFish >= 0 && transition.IsRunning && elapsed < transitionDuration;
        bool canFeed = !animating && fish.Length > 0;
        using (var bowl = new GraphicsPath())
        {
            bowl.AddBezier(215, 151, 211, 177, 147, 239, 147, 326);
            bowl.AddBezier(147, 326, 147, 440, 247, 490, 400, 490);
            bowl.AddBezier(400, 490, 553, 490, 653, 440, 653, 326);
            bowl.AddBezier(653, 326, 653, 239, 589, 177, 585, 151);
            bowl.CloseFigure();

            using (var glass = new LinearGradientBrush(bowl.GetBounds(), Color.FromArgb(25, 51, 67), DeepBlue, 90))
                canvas.FillPath(glass, bowl);

            GraphicsState clipped = canvas.Save();
            canvas.SetClip(bowl);
            using (var waterShape = new GraphicsPath())
            {
                float wave = (float)Math.Sin(time * 1.3) * 4;
                waterShape.AddBezier(135, 213, 275, 197 + wave, 483, 229 - wave, 665, 211);
                waterShape.AddLine(665, 211, 665, 500);
                waterShape.AddLine(665, 500, 135, 500);
                waterShape.CloseFigure();
                using (var water = new LinearGradientBrush(waterShape.GetBounds(), WaterTops[(int)season], WaterBottoms[(int)season], 90))
                    canvas.FillPath(water, waterShape);
            }

            DrawBowlFloor(canvas, time, season);
            DrawBubbles(canvas, time);
            canvas.Restore(clipped);
            if (season == Season.Winter) DrawWinterElf(canvas, bowl, time, canFeed);

            bool fishing = animating && caught;
            float sharkProgress = animating && leaving && clockOutAnimation == ClockOutAnimation.Eaten
                ? elapsed / transitionDuration : -1;
            float feedingElapsed = canFeed && season == Season.Winter && elfAnimation == ElfAnimation.FeedFish
                ? time - nextElfWalk : -1;
            if (fishing && season == Season.Winter)
                DrawIce(canvas, bowl);
            int count = fish.Length + (animating && leaving ? 1 : 0);
            float scale = (float)Math.Min(1, Math.Sqrt(3.0 / Math.Max(1, count)));
            foreach (int index in fish)
            {
                if (animating && !leaving && index == transitionFish) continue;
                DrawFish(canvas, bowl, time, scale, index, -1, false, sharkProgress, feedingElapsed);
            }
            if (animating && winterArrival)
            {
                DrawSantaSleigh(canvas, elapsed);
                DrawWinterArrivalGift(canvas, elapsed);
            }
            else if (animating && supervisorArrival)
                DrawSupervisorLimo(canvas, elapsed);
            if (animating)
                DrawFish(canvas, bowl, leaving ? transitionStart : time, scale, transitionFish,
                    elapsed / transitionDuration, leaving);

            if (fishing) DrawFisherman(canvas, season == Season.Winter, elapsed / transitionDuration);

            using (var outline = new Pen(Color.FromArgb(163, 123, 217, 226), 3))
                canvas.DrawPath(outline, bowl);
            using (var rim = new Pen(Color.FromArgb(186, 157, 226, 231), 4))
                canvas.DrawEllipse(rim, 213, 137, 374, 29);
            using (var reflection = new Pen(Color.FromArgb(82, 218, 251, 255), 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                canvas.DrawBezier(reflection, 201, 250, 183, 281, 180, 312, 186, 334);
        }
    }

    private static void DrawBowlFloor(Graphics canvas, float time, Season current)
    {
        using (var floor = new SolidBrush(FloorColors[(int)current]))
            canvas.FillEllipse(floor, 177, 436, 446, 73);

        using (var pebbles = new SolidBrush(Color.FromArgb(80, DeepBlue)))
        {
            for (int index = 0; index < 12; index++)
                canvas.FillEllipse(pebbles, 223 + index * 31, 454 + index % 3 * 9, 14 + index % 4 * 3, 5 + index % 3);
        }

        DrawOctopusRock(canvas);
        switch (current)
        {
            case Season.Winter: DrawChristmas(canvas, time); break;
            case Season.Spring: DrawFlowers(canvas, time); break;
            case Season.Summer: DrawBeach(canvas); break;
            case Season.Fall: DrawFall(canvas, time); break;
        }
    }

    private static void DrawChristmas(Graphics canvas, float time)
    {
        DrawSantasWorkshop(canvas);
        using (var trunk = new SolidBrush(Color.FromArgb(124, 79, 58)))
        using (var needles = new SolidBrush(Color.FromArgb(36, 151, 112)))
        using (var light = new SolidBrush(Color.FromArgb(255, 224, 140)))
        using (var red = new SolidBrush(Color.FromArgb(233, 98, 104)))
        {
            canvas.FillRectangle(trunk, 243, 419, 14, 33);
            for (int tier = 2; tier >= 0; tier--)
            {
                int top = 344 + tier * 25;
                int spread = 25 + tier * 10;
                canvas.FillPolygon(needles, new[] { new Point(250, top), new Point(250 - spread, top + 47), new Point(250 + spread, top + 47) });
            }
            canvas.FillEllipse(light, 244, 337, 12, 12);
            canvas.FillEllipse(red, 230, 390, 8, 8);
            canvas.FillEllipse(red, 268, 410, 9, 9);
            canvas.FillEllipse(light, 246, 404, 8, 8);
            canvas.FillEllipse(light, 222, 425, 7, 7);
            canvas.FillRectangle(red, 517, 425, 43, 31);
            canvas.FillRectangle(light, 535, 425, 7, 31);
            canvas.FillRectangle(light, 517, 435, 43, 5);
        }
        using (var snow = new SolidBrush(Color.FromArgb(180, 235, 247, 255)))
        {
            DrawPlantedCandyCane(canvas, snow, 224, 448, 0.36f, 12);
            DrawPlantedCandyCane(canvas, snow, 575, 448, 0.42f, -14);
            DrawPlantedCandyCane(canvas, snow, 558, 456, 0.25f, 10);
            for (int index = 0; index < 17; index++)
            {
                float x = 202 + index * 23 + (float)Math.Sin(time + index) * 6;
                float y = 233 + (time * (9 + index % 4) + index * 37) % 190;
                int size = 2 + index % 4;
                canvas.FillEllipse(snow, x, y, size, size);
            }
        }
    }

    private void DrawWinterElf(Graphics canvas, GraphicsPath bowl, float time, bool canFeed)
    {
        float duration;
        switch (elfAnimation)
        {
            case ElfAnimation.SnowmanMixUp: duration = SnowmanMixUpDuration; break;
            case ElfAnimation.Stumble: duration = ElfStumbleDuration; break;
            case ElfAnimation.RunawayPresent: duration = RunawayPresentDuration; break;
            case ElfAnimation.SledWipeout: duration = SledWipeoutDuration; break;
            case ElfAnimation.BlastOff: duration = ElfBlastOffDuration; break;
            case ElfAnimation.FeedFish: duration = ElfFeedingDuration; break;
            case ElfAnimation.Twerk: duration = ElfCrossingTime + ElfDanceTime; break;
            default: duration = ElfWalkDuration; break;
        }
        if (nextElfWalk < 0 || time >= nextElfWalk + duration)
        {
            const float interval = 3 * 60;
            if (nextElfWalk < 0 || time >= nextElfWalk + interval)
                nextElfWalk = time + interval;
            else
                nextElfWalk += interval;
            elfWalksRight = sceneryRandom.Next(2) == 0;
            elfAnimation = null;
        }

        float elapsed = time - nextElfWalk;
        if (elapsed < 0) return;
        if (!elfAnimation.HasValue)
        {
            int availableCount = elfNightHours ? (int)ElfAnimation.Twerk + 1 : (int)ElfAnimation.Stumble;
            if (!canFeed) availableCount--;
            int pick = sceneryRandom.Next(availableCount);
            if (!canFeed && pick >= (int)ElfAnimation.FeedFish) pick++;
            elfAnimation = (ElfAnimation)pick;
        }
        bool snowmanMixUp = elfAnimation == ElfAnimation.SnowmanMixUp;
        bool stumbling = elfAnimation == ElfAnimation.Stumble;
        bool runawayPresent = elfAnimation == ElfAnimation.RunawayPresent;
        bool sledWipeout = elfAnimation == ElfAnimation.SledWipeout;
        bool blastOff = elfAnimation == ElfAnimation.BlastOff;
        bool feeding = elfAnimation == ElfAnimation.FeedFish;
        if (feeding && !canFeed) return;
        bool launching = blastOff && elapsed >= ElfBlastOffLaunch;
        GraphicsState elfLayer = canvas.Save();
        if (!launching) canvas.SetClip(bowl, CombineMode.Intersect);
        float pauseAge = elapsed - ElfCrossingTime / 2;
        bool dancing = elfAnimation == ElfAnimation.Twerk;
        bool waving = !dancing && !stumbling && pauseAge >= 0 && pauseAge < ElfWaveTime;
        float walkingTime = elapsed - Math.Max(0, Math.Min(dancing ? ElfDanceTime : ElfWaveTime, pauseAge));
        float walk = walkingTime / ElfCrossingTime;
        float stride = (float)Math.Sin(walkingTime * 15) * Unit(Math.Abs(walkingTime - ElfCrossingTime / 2) / 0.22f);
        float lean = 0;
        float down = 0;
        float balance = 0;
        if (stumbling)
        {
            const float trip = 3.24f;
            const float resume = 5.55f;
            float before = Unit(elapsed / trip);
            float after = Unit((elapsed - resume) / (ElfStumbleDuration - resume));
            float fall = Unit((elapsed - trip) / 0.48f);
            float rise = Unit((elapsed - 4.26f) / 1.22f);
            down = fall * fall * (3 - 2 * fall) * (1 - rise * rise * (3 - 2 * rise));
            walk = 0.5f * (StaggerDistance(before) + StaggerDistance(after));
            float legProgress = elapsed < trip ? before : after;
            float moving = elapsed < trip ? Unit((trip - elapsed) / 0.25f) : Unit((elapsed - resume) / 0.32f);
            balance = moving * Math.Max(Unit(1 - Math.Abs(legProgress - 0.44f) / 0.11f),
                Unit(1 - Math.Abs(legProgress - 0.725f) / 0.08f));
            stride = (float)Math.Sin(walk * 102 + 0.68 * Math.Sin(elapsed * 5)) * moving * (1 - 0.68f * balance);
            lean = 81 * down + (float)(11 * Math.Sin(elapsed * 6) + 5 * Math.Sin(elapsed * 11)) * moving
                - balance * 25;
        }
        float across = elfWalksRight ? walk : 1 - walk;
        float x = 224 + 352 * across;
        float edge = 2 * across - 1;
        float floorY = 453 + 23 * (1 - edge * edge);
        float step = stride * 8;
        float bob = Math.Abs(stride) * 2;
        float fade = Unit(Math.Min(walk, 1 - walk) / 0.09f);
        bool wearingHat = true;
        bool surprised = false;
        float sledSeat = 0;
        float toss = 0;
        if (snowmanMixUp)
        {
            float arrive = Unit(elapsed / 2.28f);
            float leave = Unit((elapsed - 7.8f) / 2.8f);
            float shaping = elapsed >= 2.28f && elapsed < 4.68f ? (float)Math.Sin((elapsed - 2.28f) * 7) : 0;
            float recoil = Unit((elapsed - 6.65f) / 0.2f) * (1 - Unit((elapsed - 6.92f) / 0.45f));
            float doubleTake = Unit((elapsed - 7.25f) / 0.17f) * (1 - Unit((elapsed - 7.43f) / 0.35f));
            x = 225 + 179 * arrive - 160 * leave - 14 * recoil - 7 * doubleTake;
            float edgeOfBowl = (x - 400) / 176;
            floorY = SnowmanFloor - 20 * edgeOfBowl * edgeOfBowl - 13 * recoil - 4 * doubleTake;
            step = arrive < 1 || leave > 0 ? 7 * (float)Math.Sin(elapsed * 14) : 0;
            bob = Math.Abs(step) / 4 - 5 * Math.Abs(shaping);
            lean = 11 * Math.Abs(shaping) - 18 * recoil - 12 * doubleTake;
            fade = Unit(elapsed / 0.42f) * (1 - Unit((elapsed - 10.05f) / 0.55f));
            pauseAge = elapsed - 5.72f;
            waving = pauseAge >= 0 && pauseAge < 0.9f;
            wearingHat = elapsed < 4.69f;
            surprised = elapsed >= 6.7f && elapsed < 8.1f;
            DrawSnowman(canvas, elapsed);
        }
        else if (runawayPresent)
        {
            float carry = Unit(elapsed / 1.75f);
            float chase = Unit((elapsed - 2.43f) / 4.35f);
            x = 222 + 115 * carry + 231 * chase;
            floorY = 453 + 23 * (1 - (x - 400) * (x - 400) / (180 * 180));
            bool running = elapsed >= 2.43f;
            step = elapsed < 1.75f || running ? (running ? 11 : 7) * (float)Math.Sin(elapsed * (running ? 24 : 14)) : 0;
            bob = Math.Abs(step) * 0.34f;
            lean = running ? 16 : 0;
            waving = false;
            surprised = elapsed > 1.9f && elapsed < 2.58f;
            fade = Unit(elapsed / 0.35f) * (1 - Unit((elapsed - 6.52f) / 0.58f));
            DrawRunawayGift(canvas, elapsed, x, floorY - bob);
        }
        else if (sledWipeout)
        {
            const float crash = 3.25f;
            float slide = Unit(elapsed / crash);
            float progress = slide * (0.26f + 0.74f * slide);
            float tumble = Unit((elapsed - crash) / 0.68f);
            float recover = Unit((elapsed - 4.23f) / 0.64f);
            float exit = Unit((elapsed - 5.03f) / 2.37f);
            x = 222 + 267 * progress + 38 * tumble + 65 * exit;
            floorY = 415 + 58 * progress - 40 * (float)Math.Sin(Math.PI * tumble) - 9 * exit;
            sledSeat = (1 - tumble);
            lean = -12 * sledSeat + 66 * (float)Math.Sin(Math.PI * tumble);
            waving = false;
            surprised = elapsed >= crash && elapsed < 4.55f;
            step = 7 * (float)Math.Sin(elapsed * 15) * Unit(exit * 8);
            bob = -10 * sledSeat - 28 * (1 - recover) * tumble + Math.Abs(step) * 0.2f;
            fade = Unit(elapsed / 0.45f) * (1 - Unit((elapsed - 6.65f) / 0.75f));
            DrawSledWipeoutProps(canvas, elapsed, crash, x, floorY, tumble);
        }
        else if (feeding)
        {
            float arrive = Unit(elapsed / 1.95f);
            float leave = Unit((elapsed - 7.05f) / 2.65f);
            x = 224 + 108 * arrive + 239 * leave;
            float floorOffset = (x - 400) / 180;
            floorY = 453 + 23 * (1 - floorOffset * floorOffset);
            step = arrive < 1 || leave > 0 ? 7 * (float)Math.Sin(elapsed * 14) : 0;
            bob = Math.Abs(step) * 0.3f;
            fade = Unit(elapsed / 0.4f) * (1 - Unit((elapsed - 9.18f) / 0.52f));
            waving = false;
            int serving;
            float servingAge;
            if (TryGetElfServing(elapsed, out serving, out servingAge))
            {
                toss = 1 - Unit(servingAge / 0.40f);
                DrawElfCandyToss(canvas, x + 22, floorY - 49, serving, servingAge);
            }
        }
        else if (blastOff)
        {
            float arrive = Unit(elapsed / 2.25f);
            float brace = Unit((elapsed - 2.48f) / (ElfBlastOffLaunch - 2.48f));
            float ignition = elapsed - ElfBlastOffLaunch;
            float thrust = Unit(ignition / 0.9f);
            float rise = thrust * (1.42f - 0.42f * thrust);
            x = 224 + 176 * arrive + 43 * rise;
            float edgeOfFloor = 1 - arrive;
            floorY = 476 - 23 * edgeOfFloor * edgeOfFloor - 606 * rise;
            step = arrive < 1 ? 8 * (float)Math.Sin(elapsed * 15) : launching ? 9 * (1 - thrust) : 0;
            bob = Math.Abs(step) * 0.25f - 8 * brace * (1 - thrust);
            lean = -13 * brace + 78 * thrust;
            fade = Unit(elapsed / 0.42f);
            waving = false;
            surprised = launching;
            if (launching) DrawElfBlastCloud(canvas, bowl, ignition);
        }
        int alpha = (int)(255 * fade);

        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, floorY);
        canvas.ScaleTransform(snowmanMixUp || runawayPresent || sledWipeout || feeding || blastOff || waving || elfWalksRight ? 1 : -1, 1);
        if (dancing && pauseAge >= 0 && pauseAge < ElfDanceTime)
        {
            DrawElfDance(canvas, pauseAge);
            canvas.Restore(elfLayer);
            return;
        }
        using (var shadow = new SolidBrush(Color.FromArgb(alpha / 3, 28, 48, 74)))
        using (var coat = new SolidBrush(Color.FromArgb(alpha, 36, 155, 107)))
        using (var skin = new SolidBrush(Color.FromArgb(alpha, 251, 194, 144)))
        using (var red = new SolidBrush(Color.FromArgb(alpha, 217, 64, 80)))
        using (var cream = new SolidBrush(Color.FromArgb(alpha, 255, 234, 180)))
        using (var dark = new SolidBrush(Color.FromArgb(alpha, 22, 69, 57)))
        using (var tights = new Pen(red.Color, 5) { EndCap = LineCap.Round })
        using (var sleeve = new Pen(coat.Color, 5) { EndCap = LineCap.Round })
        using (var hatEdge = new Pen(dark.Color, 1.5f) { LineJoin = LineJoin.Round })
        {
            canvas.FillEllipse(shadow, -16, -3, 32, 6);
            canvas.RotateTransform(lean);
            canvas.DrawLine(tights, -5, -17 - bob, -5 - step, -4 - Math.Max(0, step) * 0.48f);
            canvas.DrawLine(tights, 5, -17 - bob, 5 + step, -4 - Math.Max(0, -step) * 0.48f);
            canvas.FillEllipse(cream, -7 - step * 0.65f, -12 - bob, 5, 3);
            canvas.FillEllipse(cream, 3 + step * 0.65f, -12 - bob, 5, 3);
            canvas.FillEllipse(dark, -8 - step, -6 - Math.Max(0, step) * 0.48f, 12, 6);
            canvas.FillEllipse(dark, 2 + step, -6 - Math.Max(0, -step) * 0.48f, 12, 6);

            canvas.TranslateTransform(0, -bob);
            float freeHandX = -10 + step - 13 * balance;
            float freeHandY = -20 - 11 * balance;
            canvas.DrawLine(sleeve, -7, -28, freeHandX, freeHandY);
            if (balance > 0) canvas.FillEllipse(skin, freeHandX - 3, freeHandY - 3, 6, 6);
            canvas.FillPolygon(coat, new[] { new Point(-7, -32), new Point(9, -32), new Point(13, -15), new Point(-10, -15) });
            canvas.FillRectangle(dark, -9, -22, 21, 4);
            canvas.FillRectangle(cream, 0, -23, 5, 6);
            canvas.FillEllipse(red, -7, -34, 19, 7);
            canvas.FillPolygon(skin, new[] { new Point(-13, -43), new Point(-4, -41), new Point(-4, -35) });
            if (waving)
            {
                canvas.FillPolygon(skin, new[] { new Point(17, -43), new Point(9, -41), new Point(9, -35) });
                canvas.FillEllipse(skin, -9, -48, 23, 18);
                canvas.FillEllipse(dark, -4, -42, 3, 3);
                canvas.FillEllipse(dark, 6, -42, 3, 3);
                canvas.DrawArc(hatEdge, -2, -42, 9, 8, 22, 140);
            }
            else
            {
                canvas.FillEllipse(skin, -8, -48, 22, 17);
                if (surprised)
                {
                    canvas.FillEllipse(cream, 3, -45, 10, 9);
                    canvas.FillEllipse(dark, 9, -43, 3, 4);
                    canvas.FillEllipse(dark, 8, -36, 5, 4);
                }
                else canvas.FillEllipse(dark, 8, -42, 3, 3);
            }
            if (wearingHat) DrawElfHat(canvas, alpha);
            else canvas.FillPie(dark, -8, -49, 21, 12, 183, 173);
            if (waving)
            {
                float raise = Unit(Math.Min(pauseAge, (snowmanMixUp ? 0.9f : ElfWaveTime) - pauseAge) / 0.24f);
                float wave = (float)Math.Sin(pauseAge * 17) * raise;
                float handX = 11 + 14 * raise + 6 * wave;
                float handY = -21 - 24 * raise + 3 * Math.Abs(wave);
                canvas.DrawLines(sleeve, new[] { new PointF(8, -28), new PointF(12 + 7 * raise, -25 - 7 * raise), new PointF(handX, handY) });
                canvas.FillEllipse(skin, handX - 3, handY - 5, 7, 9);
            }
            else if (stumbling)
            {
                float handX = 10 - step - 19 * down;
                float handY = -20 - 6 * down;
                canvas.DrawLine(sleeve, 8, -28, handX, handY);
                canvas.FillEllipse(skin, handX - 2, handY - 1, 5, 5);
                DrawElfBeer(canvas, handX + 3, handY - 4, alpha);
            }
            else if (snowmanMixUp)
            {
                float reach = elapsed >= 2.28f && elapsed < 5.5f
                    ? 8 * Math.Abs((float)Math.Sin(elapsed * 6)) : surprised ? 9 : 0;
                canvas.DrawLine(sleeve, 8, -28, 14 + reach, -20 - reach);
                canvas.FillEllipse(skin, 12 + reach, -22 - reach, 6, 6);
            }
            else if (runawayPresent || sledWipeout)
            {
                float reach = runawayPresent ? (elapsed < 1.75f ? 8 : 13) : 12 * sledSeat;
                float handY = -21 - 3 * reach / 13;
                canvas.DrawLine(sleeve, 8, -28, 13 + reach, handY);
                canvas.FillEllipse(skin, 11 + reach, handY - 2, 6, 6);
            }
            else if (feeding)
            {
                float handX = 10 + 12 * toss;
                float handY = -20 - 28 * toss;
                canvas.DrawLines(sleeve, new[] { new PointF(8, -28), new PointF(15, -24 - 10 * toss), new PointF(handX, handY) });
                canvas.FillEllipse(skin, handX - 3, handY - 3, 6, 6);
            }
            else if (launching)
            {
                canvas.DrawLine(sleeve, 7, -28, 23, -38);
                canvas.FillEllipse(skin, 21, -42, 7, 7);
            }
            else
            {
                canvas.DrawLine(sleeve, 8, -28, 10 - step, -20);
                canvas.FillEllipse(skin, 8 - step, -21, 5, 5);
            }
            if (elfAnimation == ElfAnimation.Briefcase)
            {
                DrawElfBriefcase(canvas, freeHandX, freeHandY, alpha);
                canvas.FillEllipse(skin, freeHandX - 3, freeHandY - 2, 6, 5);
            }
        }
        canvas.Restore(position);
        canvas.Restore(elfLayer);
    }

    private static void DrawElfDance(Graphics g, float age)
    {
        float edge = Math.Min(age, ElfDanceTime - age);
        float turn = Unit(edge / 0.34f);
        float squat = Unit((edge - 0.22f) / 0.42f);
        squat *= squat * (3 - 2 * squat);
        float energy = Unit((edge - 0.56f) / 0.22f);
        // Four deliberate arch/tuck cycles, then six quicker pops.
        float beat = Math.Max(0, age - 0.6f) * 2.5f;
        double phase = 2 * Math.PI * (beat + 0.5 * Math.Max(0, beat - 4));
        float pop = energy * (float)(0.82 * Math.Sin(phase) - 0.18 * Math.Sin(2 * phase));
        float sway = energy * (float)Math.Sin(beat * Math.PI);
        float hip = 1.5f * (1 - turn) + 3.6f * sway;
        float waist = -21 + squat * 5 - 4 * pop;
        float shoulder = 2 * (1 - turn) - sway;
        float top = -31 + 8 * squat - pop;
        using (var shadow = new SolidBrush(Color.FromArgb(85, 28, 48, 74)))
        using (var green = new SolidBrush(Color.FromArgb(36, 155, 107)))
        using (var dark = new SolidBrush(Color.FromArgb(22, 69, 57)))
        using (var red = new SolidBrush(Color.FromArgb(217, 64, 80)))
        using (var skin = new SolidBrush(Color.FromArgb(251, 194, 144)))
        using (var hair = new SolidBrush(Color.FromArgb(132, 62, 34)))
        using (var leg = new Pen(red, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var arm = new Pen(green, 5) { LineJoin = LineJoin.Round })
        using (var seam = new Pen(dark, 1.4f))
        {
            g.FillEllipse(shadow, -16 - 5 * turn, -3, 32 + 10 * turn, 6);
            foreach (int side in new[] { -1, 1 })
            {
                float foot = side * (5 + 9 * turn) + 3 * (1 - turn);
                float knee = foot + side * squat * (3 + pop);
                g.DrawLine(leg, foot, -4, knee, -10);
                g.DrawLine(leg, knee, -10, hip + side * 5, waist + 3);
                g.FillEllipse(Brushes.Cornsilk, foot - 2.5f, -9, 5, 2);
                g.FillEllipse(dark, foot - 6 + side * 2 * turn, -6, 12, 6);
                float hand = side * (10 + 6 * squat);
                g.DrawLines(arm, new[] { new PointF(shoulder + side * 6, top),
                    new PointF(hand + side * 3 * squat, top + 4), new PointF(hand, -20 + 8 * squat) });
                g.FillEllipse(skin, hand - 3, -23 + 8 * squat, 6, 6);
            }
            g.FillPolygon(green, new[] { new PointF(shoulder - 8, top), new PointF(shoulder + 8, top),
                new PointF(hip + 10, waist + 5), new PointF(hip - 10, waist + 5) });
            g.FillEllipse(red, shoulder - 10, top - 3, 20, 7);
            var head = g.Save();
            g.TranslateTransform(shoulder, top + 31);
            g.RotateTransform(-4 * sway + 5 * (float)Math.Sin(phase - 0.6) * energy);
            g.FillPolygon(skin, new[] { new Point(-15,-43), new Point(15,-43), new Point(0,-32) });
            g.FillEllipse(skin, -10, -48, 22, 17);
            if (turn < 0.5f) g.FillEllipse(dark, 7 + 6 * turn, -42, 3, 3);
            g.FillEllipse(hair, -11, -51, 5 + 17 * turn, 19);
            g.TranslateTransform(-2 * turn, 0);
            DrawElfHat(g, 255);
            g.Restore(head);

            // Foreshorten the coat and curve its belt as the pelvis tilts.
            g.TranslateTransform(hip, waist);
            g.RotateTransform(8 * sway);
            g.ScaleTransform(1 + 0.16f * squat + 0.07f * pop, 1 + 0.14f * pop);
            // The fabric trails the rise, then rebounds as the hips reverse.
            using (var highlight = new SolidBrush(Color.FromArgb(75, 193, 124)))
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    double lag = phase - 1.1 + side * 0.27;
                    float bounce = energy * (float)(1.85 * Math.Cos(lag) - 0.6 * Math.Sin(2 * lag));
                    float width = 11 + 2 * squat - bounce * 0.55f;
                    float height = 8 + 3 * squat + bounce;
                    float left = side * (4.5f + squat) - width / 2;
                    float y = -2 + bounce * 0.35f;
                    g.FillEllipse(green, left, y, width, height);
                    g.DrawArc(seam, left, y, width, height, 12, 156);
                    g.FillEllipse(highlight, left + 3, y + 3, 5, 2);
                }
            }
            using (var belt = new Pen(dark, 3.5f))
                g.DrawBezier(belt, -10, 0, -4, -3 * pop, 4, -3 * pop, 10, 0);
        }
    }

    private static void DrawElfBlastCloud(Graphics canvas, GraphicsPath bowl, float age)
    {
        if (age >= 1.65f) return;
        GraphicsState clipped = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        float spread = Unit(age / 0.65f);
        int alpha = (int)(215 * (1 - Unit(age / 1.65f)));
        using (var shadow = new SolidBrush(Color.FromArgb(alpha, 77, 134, 73)))
        using (var cloud = new SolidBrush(Color.FromArgb(alpha, 153, 216, 102)))
        {
            for (int puff = 0; puff < 7; puff++)
            {
                float x = 389 + (puff - 3) * (6 + 13 * spread);
                float y = 459 - (9 + 7 * (puff % 3)) * spread;
                float diameter = 12 + puff % 3 * 6 + 15 * spread;
                canvas.FillEllipse(shadow, x - diameter / 2, y - diameter / 2, diameter, diameter);
                canvas.FillEllipse(cloud, x - diameter / 2 + 3, y - diameter / 2 - 4, diameter - 5, diameter - 5);
            }
        }
        canvas.Restore(clipped);
    }

    private static bool TryGetElfServing(float elapsed, out int serving, out float age)
    {
        float sinceFirstToss = elapsed - ElfFirstToss;
        serving = (int)(Math.Max(0, sinceFirstToss) / ElfServingTime);
        age = sinceFirstToss - serving * ElfServingTime;
        return sinceFirstToss >= 0 && serving < 3;
    }

    private static PointF ElfServingSpot(int serving)
    {
        return new PointF(364 + 53 * serving, 316 - 16 * (serving % 2));
    }

    private static void DrawElfCandyToss(Graphics canvas, float startX, float startY, int serving, float age)
    {
        PointF target = ElfServingSpot(serving);
        float flight = Unit(age / 0.78f);
        float eaten = Unit((age - 0.78f) / 0.18f);
        if (eaten < 1)
        {
            float x = startX + (target.X - startX) * flight;
            float y = startY + (target.Y - startY) * flight - 38 * (float)Math.Sin(flight * Math.PI);
            float scale = 0.19f * (1 - eaten);
            GraphicsState position = canvas.Save();
            canvas.TranslateTransform(x, y);
            canvas.RotateTransform(-40 + 195 * flight);
            canvas.ScaleTransform(scale, scale);
            DrawCandyCane(canvas, -18, 55, -1);
            canvas.Restore(position);
        }

        if (age >= 0.78f && age < 1.17f)
        {
            float fizz = Unit((age - 0.78f) / 0.39f);
            using (var bubbles = new Pen(Color.FromArgb((int)(185 * (1 - fizz)), 239, 251, 255), 1.5f))
            {
                for (int bubble = 0; bubble < 3; bubble++)
                {
                    float x = target.X + (bubble - 1) * (4 + 8 * fizz);
                    float y = target.Y - 22 * fizz - 4 * bubble;
                    canvas.DrawEllipse(bubbles, x - 2, y - 2, 4 + bubble, 4 + bubble);
                }
            }
        }
    }

    private static void DrawRunawayGift(Graphics canvas, float seconds, float elfX, float elfY)
    {
        float escape = Unit((seconds - 2.08f) / 4.55f);
        float hop = Unit((seconds - 1.75f) / 0.33f);
        float x = seconds < 1.75f ? elfX + 22 : 359 + 224 * escape;
        float floor = 453 + 23 * (1 - (x - 400) * (x - 400) / (180 * 180));
        float stride = (float)Math.Sin((seconds - 2.08f) * 25);
        float y = seconds < 2.08f ? elfY - 18 - 7 * (float)Math.Sin(hop * Math.PI) + 11 * hop
            : floor - 8 - Math.Abs(stride) * 5;
        int alpha = (int)(255 * Unit(seconds / 0.35f) * (1 - Unit((seconds - 6.2f) / 0.65f)));
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        if (seconds >= 2.08f)
        {
            using (var shoes = new Pen(Color.FromArgb(alpha, 87, 47, 62), 3) { EndCap = LineCap.Round })
            {
                canvas.DrawLines(shoes, new[] { new PointF(-6, -3), new PointF(-6 + stride * 8, 5), new PointF(-2 + stride * 8, 7) });
                canvas.DrawLines(shoes, new[] { new PointF(6, -3), new PointF(6 - stride * 8, 5), new PointF(10 - stride * 8, 7) });
            }
        }
        canvas.RotateTransform(seconds < 2.08f ? -20 * (float)Math.Sin(hop * Math.PI) : 12 * stride);
        canvas.ScaleTransform(0.32f, 0.32f);
        DrawFallingPresent(canvas, 0, 0, alpha);
        canvas.Restore(position);
    }

    private static void DrawSledWipeoutProps(Graphics canvas, float seconds, float crash, float riderX, float riderY, float tumble)
    {
        int alpha = (int)(255 * Unit(seconds / 0.5f) * (1 - Unit((seconds - 6.7f) / 0.7f)));
        using (var bank = new SolidBrush(Color.FromArgb(alpha, 176, 213, 233)))
        using (var snow = new SolidBrush(Color.FromArgb(alpha, 232, 247, 252)))
        {
            canvas.FillEllipse(bank, 510, 445, 74, 24);
            canvas.FillEllipse(snow, 518, 442, 45, 19);
            canvas.FillEllipse(snow, 541, 445, 33, 14);
        }

        float sledX = seconds < crash ? riderX : 489 + 81 * tumble;
        float sledY = seconds < crash ? riderY : 473 - 47 * (float)Math.Sin(tumble * Math.PI) - 11 * tumble;
        int sledAlpha = (int)(alpha * (1 - Unit((tumble - 0.72f) / 0.28f)));
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(sledX, sledY);
        canvas.RotateTransform(7 + 144 * tumble);
        using (var rail = new Pen(Color.FromArgb(sledAlpha, 255, 202, 124), 3) { EndCap = LineCap.Round })
        using (var seat = new SolidBrush(Color.FromArgb(sledAlpha, 197, 60, 77)))
        {
            canvas.FillRectangle(seat, -21, -8, 43, 6);
            canvas.DrawLine(rail, -15, -2, -13, 5);
            canvas.DrawLine(rail, 13, -2, 15, 5);
            canvas.DrawBezier(rail, -25, 5, -9, 9, 29, 8, 27, -4);
        }
        canvas.Restore(position);

        float burst = Unit((seconds - crash) / 0.87f);
        if (seconds < crash || burst >= 1) return;
        using (var powder = new SolidBrush(Color.FromArgb((int)(209 * (1 - burst * burst)), 240, 250, 255)))
        {
            for (int flake = 0; flake < 8; flake++)
            {
                float x = 516 + (flake - 3.5f) * (6 + 5 * burst);
                float y = 450 - (22 + 9 * (flake % 3)) * burst + 24 * burst * burst;
                float size = 12 + flake % 3 * 3 + 9 * burst;
                canvas.FillEllipse(powder, x - size / 2, y - size / 2, size, size);
            }
        }
    }

    private static void DrawElfHat(Graphics canvas, int alpha)
    {
        using (var hat = new SolidBrush(Color.FromArgb(alpha, 74, 188, 119)))
        using (var pom = new SolidBrush(Color.FromArgb(alpha, 217, 64, 80)))
        using (var edge = new Pen(Color.FromArgb(alpha, 22, 69, 57), 1.5f) { LineJoin = LineJoin.Round })
        using (var brim = new Pen(Color.FromArgb(alpha, 255, 234, 180), 4.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var shape = new GraphicsPath())
        {
            shape.AddBezier(-10, -48, -11, -55, -11, -65, -19, -67);
            shape.AddBezier(-19, -67, -22, -68, -25, -66, -27, -63);
            shape.AddBezier(-27, -63, -24, -75, -14, -77, -7, -73);
            shape.AddBezier(-7, -73, 3, -68, 6, -56, 14, -48);
            shape.CloseFigure();
            canvas.FillPath(hat, shape);
            canvas.DrawPath(edge, shape);
            canvas.DrawBezier(brim, -10, -48, -4, -49, 7, -50, 14, -47);
            canvas.FillEllipse(pom, -31, -67, 9, 9);
        }
    }

    private static void DrawSnowman(Graphics canvas, float seconds)
    {
        if (seconds < 2.36f) return;
        int alpha = (int)(255 * (1 - Unit((seconds - 9.68f) / 0.92f)));
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(SnowmanX, SnowmanFloor);
        using (var shadow = new SolidBrush(Color.FromArgb(alpha / 3, 39, 68, 91)))
        using (var snow = new SolidBrush(Color.FromArgb(alpha, 224, 242, 249)))
        using (var shine = new SolidBrush(Color.FromArgb(alpha, 247, 252, 255)))
        using (var outline = new Pen(Color.FromArgb(alpha, 123, 177, 203), 2))
        using (var coal = new SolidBrush(Color.FromArgb(alpha, 29, 49, 68)))
        using (var carrot = new SolidBrush(Color.FromArgb(alpha, 253, 147, 69)))
        using (var scarf = new SolidBrush(Color.FromArgb(alpha, 213, 71, 91)))
        using (var twig = new Pen(Color.FromArgb(alpha, 96, 59, 48), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float baseSize = Unit((seconds - 2.36f) / 0.76f);
            canvas.FillEllipse(shadow, -27 * baseSize, -4, 54 * baseSize, 8);
            for (int index = 0; index < 3; index++)
            {
                float build = Unit((seconds - 2.36f - 0.67f * index) / 0.72f);
                if (build == 0) continue;
                float diameter = (48 - index * 9) * build;
                float left = -diameter / 2 - 21 * (1 - build);
                float top = -25 * index - diameter;
                canvas.FillEllipse(snow, left, top, diameter, diameter);
                canvas.DrawEllipse(outline, left, top, diameter, diameter);
                canvas.FillEllipse(shine, left + diameter * 0.16f, top + diameter * 0.12f, diameter * 0.48f, diameter * 0.22f);
            }
            if (seconds >= 4.42f)
            {
                float raise = Unit((seconds - 6.58f) / 0.24f) * (1 - Unit((seconds - 7.82f) / 0.42f));
                float wave = (float)Math.Sin((seconds - 6.58f) * 15) * raise;
                float armX = -40 + 9 * wave;
                float armY = -41 - 20 * raise;
                canvas.DrawLines(twig, new[] { new PointF(-14,-37), new PointF(-28,-40), new PointF(armX,armY) });
                canvas.DrawLine(twig, armX, armY, armX - 2, armY - 7);
                canvas.DrawLine(twig, armX, armY, armX - 7, armY - 4);
                canvas.DrawLine(twig, 15, -35, 33, -45);
                canvas.DrawLine(twig, 33, -45, 39, -44);
                canvas.DrawLine(twig, 33, -45, 35, -51);
                canvas.FillRectangle(scarf, -15, -52, 30, 7);
                canvas.FillRectangle(scarf, 8, -48, 6, 14);
                canvas.FillEllipse(coal, -9, -69, 4, 4);
                canvas.FillEllipse(coal, 3, -69, 4, 4);
                canvas.FillEllipse(coal, -2, -59, 4, 3);
                canvas.FillEllipse(coal, -2, -40, 4, 4);
                canvas.FillEllipse(coal, -2, -30, 4, 4);
                canvas.FillPolygon(carrot, new[] { new Point(-4,-65), new Point(-16,-62), new Point(-3,-61) });
            }
            if (seconds >= 4.69f)
            {
                float place = Unit((seconds - 4.69f) / 0.8f);
                canvas.TranslateTransform(-51 * (1 - place), -27 * place - 41 * (float)Math.Sin(Math.PI * place));
                canvas.RotateTransform(-16 * (float)Math.Sin(Math.PI * place));
                DrawElfHat(canvas, alpha);
            }
        }
        canvas.Restore(position);
    }

    private static float StaggerDistance(float progress)
    {
        for (int index = 1; index < StaggerSteps.Length; index++)
        {
            PointF end = StaggerSteps[index];
            if (progress > end.X) continue;
            PointF start = StaggerSteps[index - 1];
            float phase = (progress - start.X) / (end.X - start.X);
            float eased = 0.3f * phase + 0.7f * phase * phase * (3 - 2 * phase);
            return start.Y + (end.Y - start.Y) * eased;
        }
        return 1;
    }

    private static void DrawElfBriefcase(Graphics canvas, float x, float y, int alpha)
    {
        using (var leather = new SolidBrush(Color.FromArgb(alpha, 139, 83, 49)))
        using (var flap = new SolidBrush(Color.FromArgb(alpha, 183, 116, 67)))
        using (var clasp = new SolidBrush(Color.FromArgb(alpha, 242, 196, 104)))
        using (var edge = new Pen(Color.FromArgb(alpha, 77, 48, 39), 1.6f) { LineJoin = LineJoin.Round })
        {
            canvas.DrawArc(edge, x - 4, y, 8, 9, 180, 180);
            canvas.FillRectangle(leather, x - 11, y + 5, 22, 13);
            canvas.FillRectangle(flap, x - 11, y + 5, 22, 6);
            canvas.DrawRectangle(edge, x - 11, y + 5, 22, 13);
            canvas.FillRectangle(clasp, x - 5, y + 9, 3, 4);
            canvas.FillRectangle(clasp, x + 3, y + 9, 3, 4);
        }
    }

    private static void DrawElfBeer(Graphics canvas, float x, float y, int alpha)
    {
        using (var glass = new Pen(Color.FromArgb(alpha, 255, 222, 157), 1.6f))
        using (var beer = new SolidBrush(Color.FromArgb(alpha, 223, 130, 40)))
        using (var foam = new SolidBrush(Color.FromArgb(alpha, 255, 244, 217)))
        {
            canvas.DrawEllipse(glass, x + 10, y - 4, 7, 8);
            canvas.FillRectangle(beer, x, y - 7, 12, 13);
            canvas.DrawRectangle(glass, x, y - 7, 12, 13);
            canvas.FillEllipse(foam, x - 1, y - 9, 7, 5);
            canvas.FillEllipse(foam, x + 4, y - 10, 9, 6);
        }
    }

    private static void DrawSantasWorkshop(Graphics canvas)
    {
        using (var shadow = new SolidBrush(Color.FromArgb(100, 24, 53, 84)))
        using (var siding = new SolidBrush(Color.FromArgb(152, 60, 68)))
        using (var trim = new SolidBrush(Color.FromArgb(89, 37, 53)))
        using (var door = new SolidBrush(Color.FromArgb(35, 104, 89)))
        using (var snow = new SolidBrush(Color.FromArgb(226, 246, 251)))
        using (var snowShade = new Pen(Color.FromArgb(166, 207, 227), 10) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var roofSnow = new Pen(snow.Color, 8) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var seams = new Pen(Color.FromArgb(54, 78, 24, 44), 1))
        using (var glow = new SolidBrush(Color.FromArgb(49, 255, 193, 99)))
        using (var pane = new LinearGradientBrush(new Rectangle(348, 394, 104, 29),
            Color.FromArgb(255, 236, 160), Color.FromArgb(247, 165, 77), 90))
        using (var lettering = new SolidBrush(Color.FromArgb(255, 236, 179)))
        using (var signFont = new Font("Segoe UI", 10, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            canvas.FillEllipse(shadow, 321, 441, 158, 15);
            canvas.FillRectangle(siding, 336, 369, 128, 77);
            for (int y = 384; y < 446; y += 8)
                canvas.DrawLine(seams, 336, y, 464, y);
            canvas.FillRectangle(trim, 438, 332, 15, 33);
            canvas.FillEllipse(snow, 435, 327, 21, 10);

            var gable = new[] { new Point(320, 375), new Point(400, 328), new Point(480, 375) };
            canvas.FillPolygon(trim, gable);
            canvas.DrawLines(snowShade, gable);
            canvas.DrawLines(roofSnow, new[] { new Point(320, 372), new Point(400, 325), new Point(480, 372) });
            canvas.FillEllipse(snow, 327, 367, 21, 11);
            canvas.FillEllipse(snow, 460, 369, 13, 9);

            canvas.FillRectangle(trim, 349, 372, 102, 17);
            canvas.DrawString("Santa's Workshop", signFont, lettering, new RectangleF(349, 372, 102, 17), align);
            foreach (int windowX in new[] { 346, 428 })
            {
                canvas.FillEllipse(glow, windowX - 10, 385, 46, 50);
                canvas.FillRectangle(trim, windowX, 393, 26, 30);
                canvas.FillRectangle(pane, windowX + 3, 396, 20, 24);
                canvas.FillRectangle(trim, windowX + 12, 395, 2, 26);
                canvas.FillRectangle(trim, windowX + 2, 406, 22, 2);
                canvas.FillRectangle(snow, windowX - 2, 421, 30, 3);
            }
            canvas.FillEllipse(trim, 381, 399, 38, 34);
            canvas.FillRectangle(trim, 381, 416, 38, 30);
            canvas.FillEllipse(door, 385, 403, 30, 28);
            canvas.FillRectangle(door, 385, 417, 30, 29);
            canvas.FillEllipse(lettering, 408, 427, 3, 3);
            canvas.FillEllipse(snow, 326, 439, 42, 11);
            canvas.FillEllipse(snow, 441, 440, 30, 9);
        }
    }

    private static void DrawFlowers(Graphics canvas, float time)
    {
        using (var stem = new Pen(Color.FromArgb(123, 211, 146), 4))
        using (var center = new SolidBrush(Color.FromArgb(255, 221, 135)))
        {
            for (int index = 0; index < 6; index++)
            {
                float root = index < 3 ? 225 + index * 26 : 505 + (index - 3) * 26;
                float x = root + 9 * (float)Math.Sin(time * 1.4 + index);
                float y = 395 - 20 * (index % 3);
                canvas.DrawBezier(stem, root, 457, root - 12, 427, x + 7, y + 23, x, y);
                using (var petals = new SolidBrush(PetalColors[index % PetalColors.Length]))
                {
                    for (int petal = 0; petal < 5; petal++)
                    {
                        double angle = petal * Math.PI * 2 / 5;
                        canvas.FillEllipse(petals, x + 11 * (float)Math.Cos(angle) - 7,
                            y + 11 * (float)Math.Sin(angle) - 7, 14, 14);
                    }
                }
                canvas.FillEllipse(center, x - 6, y - 6, 12, 12);
            }
        }
    }

    private static void DrawBeach(Graphics canvas)
    {
        using (var pole = new Pen(Color.FromArgb(255, 234, 193), 5))
        using (var coral = new SolidBrush(Color.FromArgb(244, 115, 103)))
        using (var cream = new SolidBrush(Color.FromArgb(255, 229, 172)))
        using (var blue = new SolidBrush(Color.FromArgb(59, 154, 214)))
        {
            canvas.DrawLine(pole, 251, 389, 245, 455);
            canvas.FillPie(coral, 196, 355, 110, 76, 180, 180);
            canvas.FillPie(cream, 219, 355, 64, 76, 180, 180);
            canvas.FillPie(coral, 239, 355, 24, 76, 180, 180);
            canvas.FillEllipse(cream, 523, 409, 43, 43);
            canvas.FillPie(coral, 523, 409, 43, 43, 270, 110);
            canvas.FillPie(blue, 523, 409, 43, 43, 120, 83);
            canvas.FillEllipse(cream, 540, 426, 9, 9);
        }
    }

    private static void DrawFall(Graphics canvas, float time)
    {
        using (var orange = new SolidBrush(Color.FromArgb(244, 146, 64)))
        using (var shadow = new SolidBrush(Color.FromArgb(194, 84, 54)))
        using (var stem = new Pen(Color.FromArgb(127, 152, 88), 5))
        {
            for (int index = 0; index < 3; index++)
            {
                int x = index == 0 ? 241 : 501 + index * 24;
                int y = index == 2 ? 437 : 424;
                canvas.DrawLine(stem, x, y, x + 4, y - 12);
                canvas.FillEllipse(shadow, x - 31, y - 2, 62, 33);
                canvas.FillEllipse(orange, x - 19, y - 3, 38, 35);
            }
        }
        for (int index = 0; index < 12; index++)
        {
            float x = 209 + index * 34 + 12 * (float)Math.Sin(time * 1.3 + index);
            float y = 236 + (time * (9 + index % 4) + index * 47) % 177;
            GraphicsState leaf = canvas.Save();
            canvas.TranslateTransform(x, y);
            canvas.RotateTransform((float)Math.Sin(time + index) * 48);
            using (var color = new SolidBrush(LeafColors[index % LeafColors.Length]))
            {
                canvas.FillPolygon(color, new[]
                {
                    new Point(-7, 0), new Point(-9, -5), new Point(-4, -4), new Point(0, -10),
                    new Point(4, -4), new Point(9, -5), new Point(7, 0), new Point(0, 8)
                });
            }
            canvas.Restore(leaf);
        }
    }

    private static void DrawBubbles(Graphics canvas, float time)
    {
        using (var ring = new Pen(Color.FromArgb(123, 181, 230, 241), 1.7f))
        {
            for (int index = 0; index < 10; index++)
            {
                float x = (index % 2 == 0 ? 252 : 539) + (float)Math.Sin(time * 1.5 + index) * 9;
                float y = 446 - (time * (19 + index % 3 * 4) + index * 43) % 228;
                float diameter = 4 + index % 4 * 3;
                canvas.DrawEllipse(ring, x, y, diameter, diameter);
            }
        }
    }

    private static float FishDepth(int index)
    {
        return 275 + index * 47 % 140;
    }

    private void DrawFish(Graphics canvas, GraphicsPath bowl, float time, float scale, int index, float progress, bool leaving,
        float sharkProgress = -1, float feedingElapsed = -1)
    {
        int style = index % 3;
        int color = index % FishColors.Length;
        float depth = FishDepth(index);
        double speed = 0.64 + 0.09 * (index % 4);
        double offset = index * 2.4;
        float size = scale * (1.0f - 0.15f * (index % 3));
        double cycle = time * speed + offset;
        float x = 400 + (float)Math.Sin(cycle) * 152;
        float y = depth + (float)Math.Sin(cycle * 1.7) * 13;
        PointF strikeOrigin = new PointF(x, y);
        float direction = Math.Cos(cycle) >= 0 ? 1 : -1;
        float tail = (float)Math.Sin(time * 10 + offset) * 5;
        if (sharkProgress >= 0)
        {
            // Dart away as the shark enters, then ease back after it passes.
            float dart = Math.Min(1, Math.Max(0, (sharkProgress - 0.12f) / 0.24f));
            float recover = Math.Min(1, Math.Max(0, (sharkProgress - 0.68f) / 0.32f));
            float panic = (1 - (1 - dart) * (1 - dart)) * (1 - recover * recover * (3 - 2 * recover));
            bool hideAbove = depth < FishDepth(transitionFish);
            float refugeY = hideAbove ? 255 + index % 3 * 8 : 425 + index % 3 * 8;
            float refugeX = 280 + index % 5 * 60;
            x += (refugeX - x) * panic;
            y += (refugeY - y) * panic;
            tail += (float)Math.Sin(time * 39 + offset) * 8 * panic;
        }
        int serving;
        float servingAge;
        if (TryGetElfServing(feedingElapsed, out serving, out servingAge) && index == fish[serving % fish.Length])
        {
            PointF target = ElfServingSpot(serving);
            float approach = Unit(servingAge / 0.74f);
            float recover = Unit((servingAge - 0.97f) / (ElfServingTime - 0.97f));
            float focus = approach * approach * (3 - 2 * approach) * (1 - recover * recover * (3 - 2 * recover));
            x += (target.X - direction * 29 * size - x) * focus;
            y += (target.Y - y) * focus;
            tail += (float)Math.Sin(time * 21 + offset) * 5 * focus;
        }
        float bodyHeight = style == 1 ? 29 : style == 2 ? 34 : 42;
        int alpha = 255;
        float rotation = 0;
        float squash = 0;
        bool maskedStrike = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.MaskedDiver;
        bool dying = progress >= 0 && leaving &&
            (clockOutAnimation == ClockOutAnimation.Floats || (maskedStrike && progress >= MaskedDiverImpact));
        bool eaten = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.Eaten;
        bool beamedUp = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.Ufo;
        bool rocketRide = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.Rocket;
        bool octopusGrab = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.Octopus;
        bool hookedByCane = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.CandyCane;
        bool hitByPresent = progress >= 0 && leaving && clockOutAnimation == ClockOutAnimation.Present;
        bool winterArrival = progress >= 0 && IsWinterArrival(index, leaving);
        if (progress >= 0)
        {
            if (hookedByCane)
            {
                float drop = Math.Min(1, progress / 0.36f);
                float lift = Math.Max(0, Math.Min(1, (progress - 0.44f) / 0.49f));
                float rise = lift * lift * (3 - 2 * lift);
                x += (400 - x) * Math.Min(1, rise * 3);
                y += (-60 - y) * rise;
                rotation = -16 * direction * Math.Min(1, rise * 5);
                tail = (float)Math.Sin(progress * 66 + offset) * 5 * (1 - rise);
                double angle = rotation * Math.PI / 180;
                float mouthX = x + size * (float)(direction * 27 * Math.Cos(angle) + 6 * Math.Sin(angle));
                float mouthY = y + size * (float)(direction * 27 * Math.Sin(angle) - 6 * Math.Cos(angle));
                DrawCandyCane(canvas, 400 + (mouthX - 400) * drop, -18 + (mouthY + 18) * drop * drop, direction);
            }
            else if (hitByPresent)
            {
                const float contact = 0.43f;
                const float impact = 0.63f;
                float drop = Math.Min(1, progress / contact);
                float plunge = Math.Max(0, Math.Min(1, (progress - contact) / (impact - contact)));
                squash = Math.Max(0, Math.Min(1, (progress - impact) / 0.07f));
                float halfHeight = bodyHeight * size / 2;
                float landingX = 400 + (x - 400) * 0.72f;
                float offsetFromCenter = (landingX - 400) / 152;
                float floorY = 478 - 30 * offsetFromCenter * offsetFromCenter;
                float squashedHalfHeight = halfHeight * (1 - 0.82f * squash);
                x += (landingX - x) * plunge;
                y += (floorY - halfHeight - y) * plunge + (halfHeight - squashedHalfHeight);
                float bottom = y - squashedHalfHeight;
                float giftFade = Math.Max(0, (progress - 0.82f) / 0.18f);
                DrawFallingPresent(canvas, x, -18 + (bottom + 18) * drop * drop,
                    (int)(255 * (1 - giftFade)));
                float splatterAge = (progress - impact) / 0.19f;
                if (splatterAge >= 0 && splatterAge < 1)
                    DrawPresentSplatter(canvas, bowl, x, floorY, splatterAge);
                tail = (float)Math.Sin(progress * 73 + offset) * 5 * (1 - squash);
                float fade = Math.Max(0, Math.Min(1, (progress - 0.74f) / 0.22f));
                alpha = (int)(255 * (1 - fade));
                if (alpha == 0) return;
            }
            else if (dying || maskedStrike)
            {
                if (maskedStrike) DrawMaskedDiver(canvas, bowl, x, y, progress);
                float deathProgress = maskedStrike
                    ? Math.Max(0, (progress - MaskedDiverImpact) / (1 - MaskedDiverImpact)) : progress;
                float roll = Math.Min(1, deathProgress / 0.3f);
                float floatUp = Math.Min(1, deathProgress / 0.7f);
                floatUp = floatUp * floatUp * (3 - 2 * floatUp);
                y += (227 - y) * floatUp;
                x += 18 * direction * floatUp;
                rotation = 180 * direction * roll;
                tail *= 1 - roll;
                float fade = Math.Max(0, (deathProgress - 0.75f) / 0.25f);
                alpha = (int)(255 * (1 - fade));
            }
            else if (eaten)
            {
                DrawShark(canvas, bowl, x, y, progress);
                if (progress >= 0.55f) return;
                float gulp = Math.Max(0, (progress - 0.45f) / 0.1f);
                x += 20 * gulp;
                size *= 1 - 0.85f * gulp;
                alpha = (int)(255 * (1 - gulp));
                tail = (float)Math.Sin(progress * 90) * 6;
            }
            else if (beamedUp)
            {
                DrawUfo(canvas, progress);
                if (progress >= 0.73f) return;
                float pull = Unit((progress - 0.28f) / 0.15f);
                float lift = Unit((progress - 0.34f) / 0.39f);
                float rise = lift * lift * (3 - 2 * lift);
                x += (400 - x) * pull * pull * (3 - 2 * pull);
                y += (122 - y) * rise;
                rotation = -23 * direction * rise;
                tail = 6 * (float)Math.Sin(progress * 85 + offset);
                size *= 1 - 0.48f * rise;
                alpha = (int)(255 * (1 - Unit((progress - 0.61f) / 0.12f)));
            }
            else if (rocketRide)
            {
                DrawFishRocket(canvas, bowl, progress);
                PointF cockpit = RocketPosition(progress);
                float board = Unit((progress - 0.28f) / 0.15f);
                board = board * board * (3 - 2 * board);
                x += (cockpit.X - x) * board;
                y += (cockpit.Y - y) * board;
                size *= 1 - 0.48f * board;
                rotation = RocketTilt(progress) * board;
                tail *= 1 - board;
            }
            else if (octopusGrab)
            {
                DrawOctopus(canvas, bowl, progress);
                float vanish = OctopusEase((progress - 0.64f) / 0.17f);
                if (vanish >= 1) return;
                PointF octopus = OctopusPosition(progress);
                float grab = OctopusEase((progress - 0.22f) / 0.26f);
                float escape = OctopusEscape(progress);
                x += direction * 17 * (float)Math.Sin(progress * 6) * (1 - grab);
                y += 6 * (float)Math.Sin(progress * 14) * (1 - grab);
                x += (octopus.X - 113 - x) * grab;
                y += (octopus.Y - 63 + 28 * escape - y) * grab;
                rotation = (-19 + 14 * (float)Math.Sin((progress - 0.34f) * 23) * (1 - escape)) * grab;
                tail = (float)Math.Sin(progress * 117) * (4 + 5 * grab) * (1 - vanish);
                alpha = (int)(255 * (1 - vanish));
            }
            else if (leaving)
            {
                float seconds = progress * 6f;
                float rise = Math.Max(0, Math.Min(1, (seconds - 1.5f) / 3f));
                rise = rise * rise * (3 - 2 * rise);
                if (season == Season.Winter)
                {
                    x += (400 - direction * 27 * size - x) * Math.Min(1, rise * 2);
                    y += (185 - y) * rise;
                    float walk = Math.Max(0, Math.Min(1, (seconds - 4.7f) / 1.3f));
                    x += 420 * walk;
                }
                else
                {
                    x += (570 - x) * rise;
                    y += (137 - y) * rise;
                    float walk = Math.Max(0, Math.Min(1, (seconds - 4.7f) / 1.3f));
                    x += 420 * walk;
                }
                rotation = 0;
                tail = (float)Math.Sin(seconds * 9 + offset) * 5;
                float hookX = x + direction * 27 * size;
                float hookY = y - 4 * size;
                float cast = Math.Min(1, seconds / 1.5f);
                float walkOffset = 420 * Math.Max(0, Math.Min(1, (seconds - 4.7f) / 1.3f));
                float rodX = (season == Season.Winter ? 375 : 520) + walkOffset;
                float rodY = season == Season.Winter ? 154 : 104;
                using (var line = new Pen(Color.FromArgb(220, 237, 239, 224), 1.5f))
                {
                    if (season == Season.Winter && hookY > 208)
                    {
                        canvas.DrawLine(line, rodX, rodY, 400, 208);
                        canvas.DrawLine(line, 400, 208, 400 + (hookX - 400) * cast, 208 + (hookY - 208) * cast);
                    }
                    else
                        canvas.DrawLine(line, rodX, rodY, rodX + (hookX - rodX) * cast, rodY + (hookY - rodY) * cast);
                }
            }
            else if (winterArrival)
            {
                float seconds = progress * WinterArrivalDuration;
                if (seconds < WinterFishReveal) return;
                float reveal = Unit((seconds - WinterFishReveal) / 0.62f);
                float settle = Unit((seconds - 4.82f) / (WinterArrivalDuration - 4.82f));
                settle = settle * settle * (3 - 2 * settle);
                x = 400 + (x - 400) * settle;
                float boxY = WinterGiftFloor - 23 - 47 * reveal;
                y = boxY + (y - boxY) * settle;
                size *= 0.48f + 0.52f * reveal;
                alpha = (int)(255 * reveal);
                rotation = -25 * direction * (1 - reveal);
            }
            else
            {
                // Hold above the rim briefly, then accelerate into the water.
                float seconds = progress * 4.5f;
                bool limo = index == supervisorFish;
                if (limo && seconds < 1.8f) return;
                float drop = Math.Max(0, Math.Min(1, (seconds - (limo ? 1.8f : 0.35f)) / 0.8f));
                float settle = Math.Max(0, Math.Min(1, (seconds - (limo ? 2.6f : 1.15f)) / 0.8f));
                x = 400 + (x - 400) * settle;
                y = 100 + (270 - 100) * drop * drop + (y - 270) * settle;
                rotation = 70 * direction * (1 - settle);
                if (settle < 1) tail = 0;
            }
        }
        GraphicsState transform = canvas.Save();
        if (progress < 0 || dying || maskedStrike || eaten || hitByPresent || winterArrival || octopusGrab ||
            (rocketRide && progress < RocketLaunch) ||
            (!leaving && progress * 4.5f >= (index == supervisorFish ? 2.6f : 1.15f)))
            canvas.SetClip(bowl, CombineMode.Intersect);
        canvas.TranslateTransform(x, y);
        canvas.RotateTransform(rotation);
        canvas.ScaleTransform(direction * size * (1 + 0.18f * squash), size * (1 - 0.82f * squash));

        using (var fin = new SolidBrush(Color.FromArgb(alpha, FishMarkings[color])))
        using (var body = new SolidBrush(Color.FromArgb(alpha, FishColors[color])))
        using (var dark = new SolidBrush(Color.FromArgb(alpha, DeepBlue)))
        {
            canvas.FillPolygon(fin, new[]
            {
                new PointF(-24, 0), new PointF(-52 + tail, -18), new PointF(-48 + tail, 0), new PointF(-52 + tail, 18)
            });
            if (style != 0)
                canvas.FillPolygon(fin, new[] { new PointF(-15, -7), new PointF(0, -30), new PointF(15, -7) });
            canvas.FillEllipse(body, -31, -bodyHeight / 2, 65, bodyHeight);

            if (style == 0)
            {
                using (var stripe = new Pen(fin.Color, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    canvas.DrawBezier(stripe, -15, -13, -8, -6, -8, 7, -14, 14);
                    canvas.DrawBezier(stripe, 3, -16, 9, -7, 9, 7, 3, 16);
                }
            }
            else if (style == 1)
                canvas.FillEllipse(fin, -23, 0, 34, 5);
            else
            {
                canvas.FillEllipse(fin, -18, -8, 9, 9);
                canvas.FillEllipse(fin, -3, 3, 7, 7);
                canvas.FillEllipse(fin, 6, -11, 5, 5);
            }
            if (dying || squash > 0)
            {
                using (var closedEye = new Pen(dark.Color, 2))
                {
                    canvas.DrawLine(closedEye, 19, -8, 26, -1);
                    canvas.DrawLine(closedEye, 26, -8, 19, -1);
                }
            }
            else
            {
                canvas.FillEllipse(dark, 19, -8, 7, 7);
                using (var shine = new SolidBrush(Color.FromArgb(alpha, Color.White)))
                    canvas.FillEllipse(shine, 22, -7, 2, 2);
            }
        }

        bool dressed;
        if (!costumes.TryGetValue(index, out dressed))
        {
            dressed = costumeRandom.Next(4) == 0;
            costumes[index] = dressed;
        }
        if (index == supervisorFish) DrawCrown(canvas, bodyHeight, alpha);
        else if (dressed) DrawCostume(canvas, bodyHeight, alpha);
        canvas.Restore(transform);

        if (rocketRide) DrawRocketCanopy(canvas, bowl, progress);

        if (maskedStrike)
        {
            float mistAge = (progress - MaskedDiverImpact) / 0.24f;
            if (mistAge >= 0 && mistAge < 1)
                DrawStrikeMist(canvas, bowl, strikeOrigin, mistAge);
        }
    }

    private static void DrawStrikeMist(Graphics canvas, GraphicsPath bowl, PointF origin, float age)
    {
        GraphicsState clipped = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        float spread = (float)Math.Sqrt(age);
        float fade = 1 - age * age;
        using (var cloud = new SolidBrush(Color.FromArgb((int)(76 * fade), 223, 28, 48)))
        using (var mist = new SolidBrush(Color.FromArgb((int)(208 * fade), 247, 51, 70)))
        {
            float width = 21 + 49 * spread;
            float height = 12 + 20 * spread;
            canvas.FillEllipse(cloud, origin.X - width / 2, origin.Y - 9 - 17 * spread, width, height);
            for (int particle = 0; particle < 9; particle++)
            {
                float x = origin.X + (particle - 4) * (3 + 7 * spread);
                float y = origin.Y - 4 - (13 + particle % 4 * 10) * spread;
                float diameter = 4 + particle % 3 * 2 + 2 * spread;
                canvas.FillEllipse(mist, x - diameter / 2, y - diameter / 2, diameter, diameter);
            }
        }
        canvas.Restore(clipped);
    }

    private static void DrawPlantedCandyCane(Graphics canvas, Brush snow, float x, float y, float scale, float lean)
    {
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        canvas.RotateTransform(lean);
        canvas.ScaleTransform(lean < 0 ? -scale : scale, -scale);
        DrawCandyCane(canvas, -39, 137, 1);
        canvas.Restore(position);
        canvas.FillEllipse(snow, x - 11, y - 3, 22, 7);
    }

    private static void DrawCandyCane(Graphics canvas, float x, float y, float direction)
    {
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        canvas.ScaleTransform(-direction, 1);
        using (var shape = new GraphicsPath())
        using (var outline = new Pen(Color.FromArgb(98, 33, 57), 20) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var candy = new Pen(Color.FromArgb(255, 247, 225), 16) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var stripes = new Pen(Color.FromArgb(223, 44, 68), 16) { DashPattern = new[] { 0.9f, 0.72f }, DashOffset = 0.4f })
        {
            shape.AddLine(-39, -137, -39, -10);
            shape.AddBezier(-39, -10, -39, 24, 0, 24, 0, 0);
            canvas.DrawPath(outline, shape);
            canvas.DrawPath(candy, shape);
            canvas.DrawPath(stripes, shape);
        }
        canvas.Restore(position);
    }

    private static void DrawFallingPresent(Graphics canvas, float x, float bottom, int alpha)
    {
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, bottom);
        using (var shadow = new SolidBrush(Color.FromArgb(alpha, 109, 24, 49)))
        using (var paper = new SolidBrush(Color.FromArgb(alpha, 191, 43, 68)))
        using (var lid = new SolidBrush(Color.FromArgb(alpha, 235, 83, 99)))
        using (var ribbon = new SolidBrush(Color.FromArgb(alpha, 255, 218, 123)))
        using (var bow = new Pen(ribbon.Color, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            canvas.FillRectangle(shadow, -43, -51, 86, 51);
            canvas.FillRectangle(paper, -43, -51, 75, 47);
            canvas.FillRectangle(lid, -47, -64, 94, 16);
            canvas.FillRectangle(ribbon, -7, -64, 14, 64);
            canvas.DrawBezier(bow, 0, -65, -39, -68, -26, -94, 0, -65);
            canvas.DrawBezier(bow, 0, -65, 39, -68, 26, -94, 0, -65);
            canvas.FillEllipse(ribbon, -6, -70, 12, 10);
        }

        canvas.Restore(position);
    }

    private static void DrawPresentSplatter(Graphics canvas, GraphicsPath bowl, float x, float floorY, float age)
    {
        GraphicsState clipped = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        int alpha = (int)(235 * (1 - age));
        using (var blood = new SolidBrush(Color.FromArgb(alpha, 224, 37, 61)))
        using (var streak = new Pen(blood.Color, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int drop = 0; drop < 3; drop++)
                {
                    float dropX = x + side * (31 + (28 + drop * 10) * age);
                    float dropY = floorY - 7 - (55 + drop * 20) * age + 55 * age * age;
                    float size = 3 + drop;
                    canvas.DrawLine(streak, dropX - side * 5, dropY + 4, dropX, dropY);
                    canvas.FillEllipse(blood, dropX - size / 2, dropY - size / 2, size, size);
                }
            }
        }
        canvas.Restore(clipped);
    }

    private static PointF RocketPosition(float progress)
    {
        float arrival = Unit(progress / 0.25f);
        float launch = Unit((progress - RocketLaunch) / (1 - RocketLaunch));
        float hover = (float)Math.Sin(progress * 24) * 4 * (1 - launch);
        return new PointF(-64 + 464 * (1 - (1 - arrival) * (1 - arrival)) + 233 * launch * launch - 38 * launch,
            350 + hover - 535 * launch * (0.37f + 0.63f * launch));
    }

    private static float RocketTilt(float progress)
    {
        float ignition = Unit((progress - RocketLaunch) / 0.31f);
        return -12 * (1 - Unit(progress / 0.25f)) + 32 * ignition -
            9 * (float)Math.Sin(ignition * Math.PI * 2);
    }

    private static void DrawFishRocket(Graphics canvas, GraphicsPath bowl, float progress)
    {
        PointF cockpit = RocketPosition(progress);
        GraphicsState position = canvas.Save();
        if (progress < RocketLaunch) canvas.SetClip(bowl, CombineMode.Intersect);
        if (progress >= RocketLaunch)
        {
            for (int bubble = 18; bubble >= 0; bubble--)
            {
                float past = progress - bubble * 0.013f;
                if (past < RocketLaunch) continue;
                PointF exhaust = RocketPosition(past);
                float spiral = (float)Math.Sin(bubble * 0.65f - progress * 42);
                int opacity = (int)((216 - 9 * bubble) * (1 - Unit((progress - 0.89f) / 0.11f)));
                using (var ring = new Pen(Color.FromArgb(opacity, 168, 246, 255), 1.9f))
                using (var glint = new SolidBrush(Color.FromArgb(opacity, 246, 255, 255)))
                {
                    float diameter = 5 + bubble * 0.8f;
                    float x = exhaust.X - RocketTilt(past) + spiral * (8 + 1.7f * bubble);
                    float y = exhaust.Y + 64 + bubble;
                    canvas.DrawEllipse(ring, x, y, diameter, diameter);
                    canvas.FillEllipse(glint, x + 2, y + 2, 2.5f, 2.5f);
                }
            }
            float breach = Unit((progress - 0.76f) / 0.12f);
            if (breach > 0 && breach < 1)
            {
                float width = 36 + 140 * breach;
                using (var ripple = new Pen(Color.FromArgb((int)(165 * (1 - breach)), 204, 254, 255), 2.3f))
                    canvas.DrawEllipse(ripple, 450 - width / 2, 144 - 4 * breach, width, 8 + 8 * breach);
            }
        }
        canvas.TranslateTransform(cockpit.X, cockpit.Y);
        canvas.RotateTransform(RocketTilt(progress));
        using (var outline = new Pen(Color.FromArgb(24, 43, 66), 2.5f) { LineJoin = LineJoin.Round })
        using (var shell = new LinearGradientBrush(new Rectangle(-34, -76, 68, 128),
            Color.FromArgb(255, 251, 222), Color.FromArgb(120, 167, 189), LinearGradientMode.Horizontal))
        using (var red = new LinearGradientBrush(new Rectangle(-45, -76, 90, 135),
            Color.FromArgb(255, 109, 83), Color.FromArgb(162, 30, 67), LinearGradientMode.Horizontal))
        using (var cockpitInterior = new LinearGradientBrush(new Rectangle(-29, -20, 58, 40),
            Color.FromArgb(10, 32, 53), Color.FromArgb(39, 93, 107), LinearGradientMode.Vertical))
        using (var gold = new SolidBrush(Color.FromArgb(255, 199, 104)))
        using (var metal = new SolidBrush(Color.FromArgb(46, 74, 99)))
        using (var shine = new Pen(Color.FromArgb(206, 255, 247, 210), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var hull = new GraphicsPath())
        using (var fins = new GraphicsPath())
        {
            if (progress >= RocketLaunch)
            {
                float length = 32 + 9 * (float)Math.Sin(progress * 165);
                using (var exhaust = new SolidBrush(Color.FromArgb(180, 58, 237, 244)))
                using (var core = new SolidBrush(Color.FromArgb(242, 236, 255, 232)))
                {
                    canvas.FillPolygon(exhaust, new[] { new PointF(-14, 55), new PointF(14, 55),
                        new PointF(9, 71), new PointF(0, 62 + length), new PointF(-8, 72) });
                    canvas.FillPolygon(core, new[] { new PointF(-8, 55), new PointF(8, 55), new PointF(0, 59 + length * 0.56f) });
                }
            }
            fins.AddBezier(-24, 12, -39, 22, -47, 46, -43, 59);
            fins.AddLine(-43, 59, -17, 46);
            fins.AddLine(-17, 46, 17, 46);
            fins.AddLine(17, 46, 43, 59);
            fins.AddBezier(43, 59, 47, 46, 39, 22, 24, 12);
            fins.CloseFigure();
            canvas.FillPath(red, fins);
            canvas.DrawPath(outline, fins);
            canvas.DrawLine(shine, -39, 49, -29, 43);
            canvas.DrawLine(shine, 29, 43, 39, 49);

            canvas.FillEllipse(metal, -18, 41, 36, 23);
            canvas.DrawEllipse(outline, -18, 41, 36, 23);
            canvas.FillRectangle(gold, -16, 53, 32, 4);
            hull.AddBezier(0, -76, -36, -60, -42, -4, -26, 43);
            hull.AddBezier(-26, 43, -17, 51, 17, 51, 26, 43);
            hull.AddBezier(26, 43, 42, -4, 36, -60, 0, -76);
            hull.CloseFigure();
            canvas.FillPath(shell, hull);
            GraphicsState nose = canvas.Save();
            canvas.SetClip(hull, CombineMode.Intersect);
            canvas.FillEllipse(red, -43, -90, 86, 56);
            canvas.FillRectangle(red, -36, 31, 72, 18);
            canvas.FillRectangle(gold, -36, 29, 72, 3);
            canvas.Restore(nose);
            canvas.DrawPath(outline, hull);
            canvas.DrawBezier(shine, -6, -64, -12, -59, -16, -54, -19, -48);
            canvas.FillEllipse(metal, -33, -25, 66, 50);
            canvas.FillEllipse(gold, -30, -22, 60, 44);
            canvas.FillEllipse(cockpitInterior, -27, -19, 54, 38);
            canvas.FillEllipse(gold, -8, 35, 4, 4);
            canvas.FillEllipse(gold, -2, 35, 4, 4);
            canvas.FillEllipse(gold, 4, 35, 4, 4);
        }
        canvas.Restore(position);
    }

    private static void DrawRocketCanopy(Graphics canvas, GraphicsPath bowl, float progress)
    {
        PointF cockpit = RocketPosition(progress);
        GraphicsState position = canvas.Save();
        if (progress < RocketLaunch) canvas.SetClip(bowl, CombineMode.Intersect);
        canvas.TranslateTransform(cockpit.X, cockpit.Y);
        canvas.RotateTransform(RocketTilt(progress));

        // Foreshorten the lid as it rotates around the fixed hinge at its top edge.
        float open = Unit((progress - 0.195f) / 0.08f);
        float close = Unit((progress - 0.44f) / 0.08f);
        float swing = open * open * (3 - 2 * open) - close * close * (3 - 2 * close);
        float projection = (float)Math.Cos(swing * 160 * Math.PI / 180);
        float centerY = -19 + 19 * projection;
        float halfHeight = Math.Max(1, 19 * Math.Abs(projection));
        float lip = -19 + 38 * projection;
        using (var belt = new Pen(Color.FromArgb(235, 26, 53, 74), 3.5f))
        using (var brass = new SolidBrush(Color.FromArgb(255, 208, 97)))
        using (var hinge = new SolidBrush(Color.FromArgb(42, 69, 91)))
        using (var rim = new Pen(Color.FromArgb(229, 172, 88), 2.2f))
        using (var glass = new SolidBrush(Color.FromArgb(55, 103, 223, 242)))
        using (var reflection = new Pen(Color.FromArgb(200, 213, 255, 250), 1.8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (progress >= 0.435f)
            {
                canvas.DrawLine(belt, -7, -9, 1, 9);
                canvas.FillRectangle(brass, -5, -3, 5, 5);
            }
            canvas.FillEllipse(glass, -27, centerY - halfHeight, 54, 2 * halfHeight);
            canvas.DrawEllipse(rim, -27, centerY - halfHeight, 54, 2 * halfHeight);
            if (halfHeight > 4)
                canvas.DrawArc(reflection, -23, centerY - halfHeight + 3, 46, 2 * halfHeight - 6,
                    projection > 0 ? 209 : 112, 60);
            canvas.FillRectangle(hinge, -6, lip - 2, 12, 4);
            canvas.FillRectangle(brass, -3, lip - 1, 6, 2);
            canvas.FillRectangle(hinge, -11, -23, 22, 7);
            canvas.FillRectangle(brass, -8, -21, 16, 2);
        }
        canvas.Restore(position);
    }

    private static float OctopusEase(float progress)
    {
        float amount = Unit(progress);
        return amount * amount * (3 - 2 * amount);
    }

    private static PointF OctopusPosition(float progress)
    {
        float peek = OctopusEase((progress - 0.04f) / 0.21f);
        float glide = OctopusEase((progress - 0.13f) / 0.29f);
        float escape = OctopusEscape(progress);
        float lift = 16 * (float)Math.Sin(glide * Math.PI);
        return new PointF(544 + 11 * peek - 85 * glide + 184 * escape,
            515 - 99 * peek - 37 * glide - lift + 124 * escape + 3 * (float)Math.Sin(progress * 13));
    }

    private static float OctopusEscape(float progress)
    {
        return OctopusEase((progress - 0.49f) / 0.48f);
    }

    private static GraphicsPath OctopusRockShape()
    {
        var rock = new GraphicsPath();
        rock.AddPolygon(new[] { new Point(493, 447), new Point(503, 410), new Point(519, 381),
            new Point(547, 360), new Point(577, 370), new Point(599, 402), new Point(609, 443),
            new Point(594, 455), new Point(527, 461) });
        return rock;
    }

    private static void DrawOctopusRock(Graphics canvas)
    {
        using (var shape = OctopusRockShape())
        using (var stone = new LinearGradientBrush(shape.GetBounds(), Color.FromArgb(107, 133, 144),
            Color.FromArgb(40, 58, 75), LinearGradientMode.Vertical))
        using (var light = new SolidBrush(Color.FromArgb(95, 152, 175, 179)))
        using (var shadow = new SolidBrush(Color.FromArgb(100, 34, 49, 66)))
        using (var seam = new Pen(Color.FromArgb(90, 30, 52, 65), 2))
        {
            canvas.FillPath(stone, shape);
            canvas.FillPolygon(light, new[] { new Point(503, 410), new Point(519, 381), new Point(547, 360),
                new Point(577, 370), new Point(555, 384), new Point(531, 388) });
            canvas.FillPolygon(shadow, new[] { new Point(555, 384), new Point(577, 370), new Point(599, 402),
                new Point(609, 443), new Point(594, 455), new Point(556, 445), new Point(570, 414) });
            canvas.DrawLines(seam, new[] { new Point(531, 388), new Point(550, 410), new Point(541, 428), new Point(556, 445) });
            canvas.DrawLines(seam, new[] { new Point(570, 414), new Point(584, 416), new Point(594, 434) });
        }
    }

    private static void DrawTaperedOctopusArm(Graphics canvas, Brush skin, Pen edge, PointF root,
        PointF shoulder, PointF curl, PointF tip)
    {
        const int steps = 14;
        var profile = new PointF[2 * (steps + 1)];
        for (int sample = 0; sample <= steps; sample++)
        {
            float t = (float)sample / steps;
            float u = 1 - t;
            float x = u * u * u * root.X + 3 * u * u * t * shoulder.X + 3 * u * t * t * curl.X + t * t * t * tip.X;
            float y = u * u * u * root.Y + 3 * u * u * t * shoulder.Y + 3 * u * t * t * curl.Y + t * t * t * tip.Y;
            float dx = u * u * (shoulder.X - root.X) + 2 * u * t * (curl.X - shoulder.X) + t * t * (tip.X - curl.X);
            float dy = u * u * (shoulder.Y - root.Y) + 2 * u * t * (curl.Y - shoulder.Y) + t * t * (tip.Y - curl.Y);
            float width = (1.15f + 6 * u) / Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dy * dy));
            profile[sample] = new PointF(x - dy * width, y + dx * width);
            profile[profile.Length - 1 - sample] = new PointF(x + dy * width, y - dx * width);
        }
        canvas.FillPolygon(skin, profile);
        canvas.DrawPolygon(edge, profile);
    }

    private static void DrawOctopus(Graphics canvas, GraphicsPath bowl, float progress)
    {
        if (progress < 0.04f) return;
        PointF center = OctopusPosition(progress);
        GraphicsState position = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        if (progress < 0.34f) canvas.SetClip(new Rectangle(0, 0, 800, 460), CombineMode.Intersect);
        using (var rock = OctopusRockShape())
            canvas.SetClip(rock, CombineMode.Exclude);
        canvas.TranslateTransform(center.X, center.Y);
        var shadow = Color.FromArgb(69, 40, 52);
        var skin = Color.FromArgb(155, 89, 81);
        var underside = Color.FromArgb(203, 139, 112);
        float reach = OctopusEase((progress - 0.24f) / 0.23f);
        float curlAmount = OctopusEase((progress - 0.35f) / 0.13f) *
            (1 - OctopusEase((progress - 0.78f) / 0.15f));
        float escape = OctopusEscape(progress);
        float tipY = -63 + 28 * escape;
        using (var outline = new Pen(shadow, 16) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var arm = new Pen(skin, 13) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var light = new Pen(Color.FromArgb(85, underside), 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var suckers = new SolidBrush(underside))
        using (var eyes = new SolidBrush(Color.FromArgb(198, 153, 103)))
        using (var pupil = new SolidBrush(Color.FromArgb(32, 27, 35)))
        using (var mottling = new SolidBrush(Color.FromArgb(55, 83, 46, 57)))
        using (var mantle = new LinearGradientBrush(new Rectangle(-51, -73, 102, 108),
            Color.FromArgb(184, 115, 91), Color.FromArgb(96, 56, 63), LinearGradientMode.ForwardDiagonal))
        using (var edge = new Pen(shadow, 2))
        using (var head = new GraphicsPath())
        using (var armSkin = new SolidBrush(skin))
        using (var curlStroke = new Pen(skin, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var curlEdge = new Pen(shadow, 11) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            for (int index = 0; index < 7; index++)
            {
                float spread = index - 3;
                float wave = (float)Math.Sin(progress * 13 + index * 1.08);
                float startX = spread * 9;
                float tipX = spread * (22 - 5 * escape) + 11 * wave - 27 * escape;
                float endY = 45 - 6 * Math.Abs(spread) + 11 * wave + 10 * escape;
                var start = new PointF(startX, 12);
                var shoulder = new PointF(startX + spread * 6 - 11 * escape, 40 + wave * 5);
                var curl = new PointF(tipX - spread * 7, endY + 13);
                var tip = new PointF(tipX, endY);
                DrawTaperedOctopusArm(canvas, armSkin, edge, start, shoulder, curl, tip);
            }

            var wrist = new PointF(-69 - 62 * reach, 32 + (tipY - 32) * reach);
            var armRoot = new PointF(-27, 15);
            var bend = new PointF(-70 - 42 * reach, 63 - 48 * reach);
            var elbow = new PointF(wrist.X - 8 * (1 - reach), wrist.Y + 24);
            canvas.DrawBezier(outline, armRoot, bend, elbow, wrist);
            canvas.DrawBezier(arm, armRoot, bend, elbow, wrist);
            canvas.DrawBezier(light, new PointF(armRoot.X, armRoot.Y - 3), new PointF(bend.X, bend.Y - 3),
                new PointF(elbow.X, elbow.Y - 3), new PointF(wrist.X, wrist.Y - 3));
            if (curlAmount >= 0.05f)
            {
                float arc = 218 * curlAmount;
                canvas.DrawArc(curlEdge, wrist.X, wrist.Y - 20, 48, 40, 180, arc);
                canvas.DrawArc(curlStroke, wrist.X, wrist.Y - 20, 48, 40, 180, arc);
                for (int cup = 1; cup <= 4; cup++)
                {
                    float angle = (180 + arc * cup / 5) * (float)Math.PI / 180;
                    float size = 2 + 2 * curlAmount;
                    canvas.FillEllipse(suckers, wrist.X + 24 + 24 * (float)Math.Cos(angle) - size / 2,
                        wrist.Y + 20 * (float)Math.Sin(angle) - size / 3, size, size * 0.72f);
                }
            }

            head.AddBezier(-44, -11, -36, -28, -44, -65, -4, -70);
            head.AddBezier(-4, -70, 30, -77, 54, -49, 45, -25);
            head.AddBezier(45, -25, 38, -7, 26, 17, 1, 23);
            head.AddBezier(1, 23, -26, 27, -51, 5, -44, -11);
            canvas.FillPath(mantle, head);
            canvas.DrawPath(edge, head);
            for (int spot = 0; spot < 29; spot++)
            {
                float x = (spot * 29) % 64 - 26;
                float y = (spot * 17) % 62 - 53;
                if (head.IsVisible(x, y)) canvas.FillEllipse(mottling, x, y, 2 + spot % 3, 2 + spot % 2);
            }
            canvas.FillEllipse(pupil, -36, -25, 24, 17);
            canvas.FillEllipse(eyes, -34, -23, 20, 13);
            canvas.FillEllipse(pupil, -32, -19, 16, 5);
            canvas.DrawBezier(edge, -37, -24, -33, -31, -22, -32, -13, -26);
        }
        canvas.Restore(position);

        // Leave a drifting ink cloud behind the retreating octopus.
        float ink = Unit((progress - 0.60f) / 0.36f);
        float density = OctopusEase(ink / 0.28f) * (1 - OctopusEase((ink - 0.47f) / 0.53f));
        if (density <= 0) return;
        PointF release = OctopusPosition(0.64f);
        GraphicsState cloud = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        for (int puff = 0; puff < 10; puff++)
        {
            double angle = puff * 2.4;
            float spread = (13 + 49 * ink) * (0.55f + 0.45f * (puff % 4) / 3);
            float x = release.X - 100 + 36 * ink + (float)Math.Cos(angle) * spread;
            float y = release.Y - 53 - 38 * ink + (float)Math.Sin(angle) * spread * 0.62f;
            float radius = 18 + ink * 38 + puff % 3 * 5;
            using (var mist = new GraphicsPath())
            {
                mist.AddEllipse(x - radius, y - radius * 0.65f, 2 * radius, 1.3f * radius);
                using (var shade = new PathGradientBrush(mist))
                {
                    shade.CenterColor = Color.FromArgb((int)(179 * density), 35, 23, 68);
                    shade.SurroundColors = new[] { Color.FromArgb(0, 35, 23, 68) };
                    canvas.FillPath(shade, mist);
                }
            }
        }
        canvas.Restore(cloud);
    }

    private static void DrawUfo(Graphics canvas, float progress)
    {
        float arrival = Unit(progress / 0.25f);
        float exit = Unit((progress - 0.76f) / 0.24f);
        float x = -86 + 486 * (1 - (1 - arrival) * (1 - arrival)) + 490 * exit * exit;
        float y = 108 + 4 * (float)Math.Sin(progress * 25) - 38 * exit;
        float beamPower = Unit((progress - UfoBeamStart) / 0.10f) * (1 - Unit((progress - 0.70f) / 0.065f));
        if (beamPower > 0)
        {
            float bottom = y + 14 + (438 - y - 14) * beamPower;
            float width = 24 + 116 * beamPower;
            using (var beam = new GraphicsPath())
            using (var light = new LinearGradientBrush(new PointF(x, y + 10), new PointF(x, bottom + 1),
                Color.FromArgb((int)(186 * beamPower), 149, 255, 211),
                Color.FromArgb((int)(56 * beamPower), 105, 246, 191)))
            using (var scan = new Pen(Color.FromArgb((int)(75 * beamPower), 212, 255, 232), 1.6f))
            {
                beam.AddPolygon(new[] { new PointF(x - 17, y + 10), new PointF(x + 17, y + 10),
                    new PointF(x + width, bottom), new PointF(x - width, bottom) });
                canvas.FillPath(light, beam);
                GraphicsState clipped = canvas.Save();
                canvas.SetClip(beam, CombineMode.Intersect);
                for (float lineY = bottom - progress * 720 % 28; lineY > y + 12; lineY -= 28)
                    canvas.DrawLine(scan, x - width, lineY, x + width, lineY);
                canvas.Restore(clipped);
            }
        }

        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        canvas.RotateTransform(-10 * (1 - arrival) - 12 * exit);
        using (var shadow = new SolidBrush(Color.FromArgb(39, 39, 82)))
        using (var hull = new LinearGradientBrush(new Rectangle(-74, -19, 148, 41),
            Color.FromArgb(199, 212, 255), Color.FromArgb(101, 101, 164), 90))
        using (var dome = new LinearGradientBrush(new Rectangle(-34, -44, 68, 43),
            Color.FromArgb(191, 255, 248), Color.FromArgb(57, 146, 166), 90))
        using (var glassTint = new SolidBrush(Color.FromArgb(33, 209, 255, 251)))
        using (var glassGlint = new Pen(Color.FromArgb(228, 253, 255), 2.8f) { StartCap = LineCap.Round })
        using (var lamp = new SolidBrush(Color.FromArgb(169, 255, 214)))
        using (var others = new SolidBrush(Color.FromArgb(151, 161, 224)))
        {
            canvas.FillEllipse(shadow, -73, -11, 146, 34);
            canvas.FillEllipse(hull, -73, -16, 146, 33);
            canvas.FillEllipse(dome, -34, -44, 68, 44);
            DrawAlienPilot(canvas, progress);
            canvas.FillEllipse(glassTint, -34, -44, 68, 44);
            canvas.DrawArc(glassGlint, -27, -38, 50, 32, 205, 64);
            canvas.FillEllipse(shadow, -26, 8, 52, 16);
            if (beamPower > 0) canvas.FillEllipse(lamp, -17, 12, 34, 9);
            int lit = (int)(progress * 46) % 7;
            for (int index = 0; index < 7; index++)
                canvas.FillEllipse(index == lit ? lamp : others, -55 + index * 17, 2, 8, 5);
        }
        canvas.Restore(position);
    }

    private static void DrawAlienPilot(Graphics canvas, float progress)
    {
        float bob = (float)Math.Sin(progress * 22) * 1.3f;
        int eyeHeight = progress >= 0.46f && progress < 0.485f ? 2 : 7;
        using (var suit = new SolidBrush(Color.FromArgb(94, 64, 151)))
        using (var skin = new SolidBrush(Color.FromArgb(153, 231, 88)))
        using (var dark = new SolidBrush(Color.FromArgb(31, 52, 79)))
        using (var panel = new SolidBrush(Color.FromArgb(64, 81, 115)))
        using (var buttons = new SolidBrush(Color.FromArgb(255, 224, 122)))
        using (var antenna = new Pen(skin.Color, 1.7f) { EndCap = LineCap.Round })
        using (var smile = new Pen(dark.Color, 1.3f) { EndCap = LineCap.Round })
        {
            canvas.FillEllipse(suit, -12, -21, 24, 17);
            canvas.DrawLine(antenna, 3, -33 + bob, 6, -41 + bob);
            canvas.FillEllipse(skin, 4, -43 + bob, 5, 4);
            canvas.FillEllipse(skin, -12, -37 + bob, 24, 22);
            canvas.FillEllipse(dark, -8, -30 + bob, 5, eyeHeight);
            canvas.FillEllipse(dark, 3, -30 + bob, 5, eyeHeight);
            canvas.DrawArc(smile, -3, -25 + bob, 6, 5, 16, 148);
            canvas.FillEllipse(panel, -20, -12, 40, 9);
            canvas.FillEllipse(skin, -13, -13, 6, 5);
            canvas.FillEllipse(skin, 7, -13, 6, 5);
            canvas.FillEllipse(buttons, -2, -9, 4, 2.5f);
        }
    }

    private static void DrawMaskedDiver(Graphics canvas, GraphicsPath bowl, float preyX, float preyY, float progress)
    {
        float direction = preyX < 400 ? 1 : -1;
        float entryX = direction > 0 ? 100 : 700;
        float strikeX = preyX - direction * 82;
        float approach = Math.Min(1, progress / 0.39f);
        float retreat = Math.Max(0, (progress - 0.59f) / 0.41f);
        float x = entryX + (strikeX - entryX) * (1 - (1 - approach) * (1 - approach));
        x += (entryX - strikeX) * retreat;
        float y = preyY - 17 * (1 - approach) - 48 * retreat;
        float turn = Math.Max(0, Math.Min(1, (progress - 0.54f) / 0.10f));
        float facing = direction * (float)Math.Cos(Math.PI * turn);
        float reach = Math.Max(0, 1 - Math.Abs(progress - MaskedDiverImpact) / 0.085f);
        float handX = 36 + 19 * reach;
        float kick = 6 * (float)Math.Sin(progress * 72);
        int alpha = (int)(255 * (1 - Math.Max(0, (progress - 0.68f) / 0.32f)));

        GraphicsState position = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        canvas.TranslateTransform(x, y);
        canvas.ScaleTransform(Math.Abs(facing) < 0.12f ? direction * 0.12f : facing, 1);
        using (var suit = new SolidBrush(Color.FromArgb(alpha, 64, 51, 76)))
        using (var hood = new SolidBrush(Color.FromArgb(alpha, 37, 32, 47)))
        using (var mask = new SolidBrush(Color.FromArgb(alpha, 229, 223, 191)))
        using (var trim = new Pen(Color.FromArgb(alpha, 170, 94, 64), 2))
        using (var blade = new SolidBrush(Color.FromArgb(alpha, 199, 224, 230)))
        using (var arm = new Pen(suit.Color, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            canvas.DrawLine(arm, -11, 8, -37, 5 + kick);
            canvas.DrawLine(arm, -13, 15, -39, 19 - kick);
            canvas.FillPolygon(hood, new[] { new PointF(-35, 1 + kick), new PointF(-56, -7 + kick), new PointF(-52, 8 + kick) });
            canvas.FillPolygon(hood, new[] { new PointF(-37, 16 - kick), new PointF(-56, 13 - kick), new PointF(-49, 26 - kick) });
            canvas.FillEllipse(suit, -30, -9, 45, 30);
            canvas.DrawLine(trim, -23, 1, -10, -4);
            canvas.FillEllipse(hood, 3, -25, 40, 39);
            canvas.FillEllipse(mask, 17, -22, 28, 35);
            canvas.FillEllipse(hood, 22, -12, 8, 5);
            canvas.FillEllipse(hood, 34, -12, 7, 5);
            canvas.DrawLines(trim, new[] { new PointF(27, -18), new PointF(31, -15), new PointF(35, -18) });
            for (int hole = 0; hole < 3; hole++)
                canvas.FillEllipse(hood, 25 + 5 * hole, 0, 2.5f, 2.5f);
            canvas.FillEllipse(hood, 30, 5, 2.5f, 2.5f);
            canvas.DrawLines(arm, new[] { new PointF(0, 8), new PointF(17, 17 - 9 * reach), new PointF(handX, 6) });
            canvas.FillRectangle(hood, handX - 3, 2, 10, 8);
            canvas.FillPolygon(blade, new[]
            {
                new PointF(handX + 6, 1), new PointF(handX + 27, 4),
                new PointF(handX + 17, 9), new PointF(handX + 6, 9)
            });
        }
        canvas.Restore(position);
    }

    private static void DrawShark(Graphics canvas, GraphicsPath bowl, float preyX, float preyY, float progress)
    {
        const float bite = 0.55f;
        float approach = Math.Min(1, progress / bite);
        float departure = Math.Max(0, (progress - bite) / (1 - bite));
        float x = 65 + (preyX - 29 - 65) * approach + (760 - preyX + 29) * departure;
        float y = preyY + 8 * (float)Math.Sin(progress * Math.PI * 4) * (1 - approach);
        float jaw = 30 * Math.Max(0, 1 - Math.Abs(progress - 0.49f) / 0.12f);
        float tail = 6 * (float)Math.Sin(progress * 55);

        GraphicsState transform = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        canvas.TranslateTransform(x, y);
        using (var body = new SolidBrush(Color.FromArgb(122, 157, 185)))
        using (var fin = new SolidBrush(Color.FromArgb(82, 116, 148)))
        using (var belly = new SolidBrush(Color.FromArgb(216, 232, 236)))
        using (var mouth = new SolidBrush(DeepBlue))
        using (var teeth = new SolidBrush(Color.White))
        using (var gills = new Pen(fin.Color, 2))
        using (var silhouette = new GraphicsPath())
        using (var underside = new GraphicsPath())
        {
            float tailX = -92 + tail;
            canvas.FillPolygon(fin, new[]
            {
                new PointF(-60, 1), new PointF(tailX, -42),
                new PointF(tailX + 10, -4), new PointF(tailX + 2, 32)
            });
            canvas.FillPolygon(fin, new[] { new PointF(-26, -18), new PointF(-30, -56), new PointF(11, -21) });
            silhouette.AddBezier(-69, 1, -36, -8, -32, -30, 9, -25);
            silhouette.AddBezier(9, -25, 35, -24, 49, -15, 59, -3);
            silhouette.AddBezier(59, -3, 53, 15, 29, 25, 4, 23);
            silhouette.AddBezier(4, 23, -31, 21, -47, 6, -69, 1);
            silhouette.CloseFigure();
            canvas.FillPath(body, silhouette);

            underside.AddBezier(-69, 1, -24, 11, 18, 14, 59, -3);
            underside.AddBezier(59, -3, 53, 15, 29, 25, 4, 23);
            underside.AddBezier(4, 23, -31, 21, -47, 6, -69, 1);
            underside.CloseFigure();
            canvas.FillPath(belly, underside);
            canvas.FillPolygon(fin, new[] { new PointF(6, 10), new PointF(-25, 41), new PointF(-14, 11) });
            for (int gill = -1; gill <= 9; gill += 5)
                canvas.DrawArc(gills, gill, -13, 9, 19, 105, 145);

            if (jaw > 0)
            {
                float top = 4 - jaw / 3;
                float bottom = 4 + jaw / 3;
                canvas.FillPolygon(mouth, new[]
                {
                    new PointF(18, 7), new PointF(51, top), new PointF(48, bottom)
                });
                for (int tooth = 29; tooth <= 45; tooth += 8)
                {
                    float edge = 7 + (top - 7) * (tooth - 18) / 33;
                    canvas.FillPolygon(teeth, new[]
                    {
                        new PointF(tooth, edge), new PointF(tooth + 5, edge + (top - 7) * 5 / 33),
                        new PointF(tooth + 3, edge + jaw / 7)
                    });
                }
            }
            else canvas.DrawLine(gills, 21, 8, 47, 5);
            canvas.FillEllipse(mouth, 35, -12, 7, 7);
            canvas.FillEllipse(teeth, 39, -11, 2, 2);
        }
        canvas.Restore(transform);
    }

    private static float Unit(float value)
    {
        return Math.Max(0, Math.Min(1, value));
    }

    private static void DrawSantaSleigh(Graphics canvas, float seconds)
    {
        float arrival = Unit(seconds / 1.23f);
        float departure = Unit((seconds - 1.69f) / 1.65f);
        if (departure >= 1) return;
        float motion = 1 - arrival + departure;
        float x = 386 - 670 * (1 - arrival) * (1 - arrival) + 610 * departure * departure;
        float y = 96 + 4 * (float)Math.Sin(seconds * 8) * motion - 38 * departure;
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        using (var red = new SolidBrush(Color.FromArgb(207, 45, 62)))
        using (var shade = new SolidBrush(Color.FromArgb(119, 25, 49)))
        using (var white = new SolidBrush(Color.FromArgb(255, 244, 218)))
        using (var skin = new SolidBrush(Color.FromArgb(244, 183, 140)))
        using (var sack = new SolidBrush(Color.FromArgb(57, 139, 99)))
        using (var gold = new Pen(Color.FromArgb(250, 201, 111), 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var harness = new Pen(Color.FromArgb(225, 180, 121), 2))
        using (var carriage = new GraphicsPath())
        {
            canvas.DrawBezier(harness, 9, -9, 50, 5, 111, -7, 136, -5);
            canvas.DrawBezier(harness, 158, -5, 179, 3, 198, -5, 224, -5);
            canvas.FillEllipse(sack, -79, -27, 37, 44);
            canvas.FillEllipse(red, -43, -29, 38, 49);
            canvas.FillEllipse(skin, -32, -49, 25, 25);
            canvas.FillEllipse(white, -27, -40, 22, 24);
            canvas.FillPolygon(red, new[] { new Point(-39, -44), new Point(-26, -68), new Point(-10, -46) });
            canvas.FillEllipse(white, -32, -70, 9, 9);
            canvas.FillRectangle(white, -40, -49, 33, 6);
            canvas.FillEllipse(shade, -15, -42, 3, 3);

            carriage.AddBezier(-83, 2, -83, -12, -71, -9, -63, 1);
            carriage.AddBezier(-63, 1, -36, 19, 9, 14, 23, -5);
            carriage.AddBezier(23, -5, 31, -12, 44, -8, 40, 0);
            carriage.AddBezier(40, 0, 33, 27, 13, 29, -55, 29);
            carriage.AddBezier(-55, 29, -73, 29, -82, 19, -83, 2);
            carriage.CloseFigure();
            canvas.FillPath(shade, carriage);
            canvas.FillEllipse(red, -74, 6, 102, 19);
            canvas.DrawBezier(gold, -79, 7, -48, 29, 23, 17, 37, -2);
            canvas.DrawLine(gold, -60, 27, -59, 36);
            canvas.DrawLine(gold, 7, 27, 9, 36);
            canvas.DrawBezier(gold, -79, 37, -49, 42, 54, 41, 51, 26);
        }

        DrawReindeer(canvas, 147, -7, seconds * 16, motion, false);
        DrawReindeer(canvas, 235, -13, seconds * 16 + 1.45f, motion, true);
        canvas.Restore(position);
    }

    private static void DrawReindeer(Graphics canvas, float x, float y, float stride, float motion, bool lead)
    {
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y + 3 * (float)Math.Sin(stride) * motion);
        float kick = 14 * (float)Math.Sin(stride) * motion;
        using (var fur = new SolidBrush(Color.FromArgb(157, 100, 74)))
        using (var chest = new SolidBrush(Color.FromArgb(226, 179, 128)))
        using (var hoof = new SolidBrush(Color.FromArgb(70, 50, 60)))
        using (var nose = new SolidBrush(lead ? Color.FromArgb(255, 79, 89) : hoof.Color))
        using (var legs = new Pen(fur.Color, 4) { EndCap = LineCap.Round })
        using (var antler = new Pen(Color.FromArgb(233, 192, 139), 2.6f) { EndCap = LineCap.Round })
        using (var collar = new Pen(Color.FromArgb(228, 65, 80), 3))
        {
            canvas.DrawLines(legs, new[] { new PointF(-13, 9), new PointF(-17 + kick, 22), new PointF(-12 + kick, 29) });
            canvas.DrawLines(legs, new[] { new PointF(9, 8), new PointF(12 - kick, 19), new PointF(19 - kick, 25) });
            canvas.FillEllipse(hoof, -15 + kick, 25, 6, 5);
            canvas.FillEllipse(hoof, 16 - kick, 21, 6, 5);
            canvas.FillEllipse(fur, -26, -8, 47, 23);
            canvas.FillPolygon(fur, new[] { new Point(-22, 0), new Point(-33, -12), new Point(-29, 4) });
            canvas.FillEllipse(fur, 9, -23, 18, 33);
            canvas.FillEllipse(fur, 15, -24, 24, 17);
            canvas.FillEllipse(chest, 25, -17, 18, 12);
            canvas.FillEllipse(nose, 37, -17, 8, 7);
            canvas.FillEllipse(hoof, 29, -21, 4, 4);
            canvas.DrawLine(collar, 12, -8, 25, -4);
            canvas.FillEllipse(chest, 19, -6, 5, 5);
            canvas.DrawLines(antler, new[] { new PointF(22, -22), new PointF(11, -34), new PointF(12, -45) });
            canvas.DrawLine(antler, 12, -35, 4, -41);
            canvas.DrawLines(antler, new[] { new PointF(28, -23), new PointF(25, -35), new PointF(31, -43) });
            canvas.DrawLine(antler, 25, -36, 21, -43);
        }
        canvas.Restore(position);
    }

    private static void DrawWinterArrivalGift(Graphics canvas, float seconds)
    {
        if (seconds < WinterGiftRelease) return;
        float drift = Unit((seconds - WinterGiftRelease) / (WinterGiftLands - WinterGiftRelease));
        float open = Unit((seconds - WinterGiftLands - 0.17f) / 0.68f);
        float x = 400 + 18 * (float)Math.Sin(drift * 10) * drift * (1 - drift) * 4;
        float y = 128 + (WinterGiftFloor - 128) * drift * (0.77f + 0.23f * drift);
        int alpha = (int)(255 * (1 - Unit((seconds - 5.85f) / 0.85f)));
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, y);
        canvas.RotateTransform(9 * (float)Math.Sin(drift * 10) * (1 - drift) * drift * 4);
        canvas.ScaleTransform(0.73f, 0.73f);
        if (open == 0)
            DrawFallingPresent(canvas, 0, 0, alpha);
        else
        {
            using (var paper = new SolidBrush(Color.FromArgb(alpha, 191, 43, 68)))
            using (var inside = new SolidBrush(Color.FromArgb(alpha, 89, 27, 55)))
            using (var lid = new SolidBrush(Color.FromArgb(alpha, 235, 83, 99)))
            using (var ribbon = new SolidBrush(Color.FromArgb(alpha, 255, 218, 123)))
            using (var bow = new Pen(ribbon.Color, 5))
            {
                canvas.FillRectangle(paper, -43, -50, 86, 50);
                canvas.FillEllipse(inside, -43, -60, 86, 20);
                canvas.FillEllipse(lid, -38, -48, 76, 8);
                canvas.FillRectangle(ribbon, -7, -44, 14, 44);
                GraphicsState lidPosition = canvas.Save();
                canvas.TranslateTransform(61 * open, -49 - 48 * (float)Math.Sin(open * Math.PI * 0.73));
                canvas.RotateTransform(53 * open);
                canvas.FillRectangle(lid, -47, -14, 94, 16);
                canvas.FillRectangle(ribbon, -7, -14, 14, 16);
                canvas.DrawBezier(bow, 0, -14, -39, -20, -25, -44, 0, -14);
                canvas.DrawBezier(bow, 0, -14, 39, -20, 25, -44, 0, -14);
                canvas.Restore(lidPosition);
            }

            float sparkle = Unit((seconds - WinterFishReveal) / 0.88f);
            if (seconds >= WinterFishReveal && sparkle < 1)
            {
                using (var star = new Pen(Color.FromArgb((int)(220 * (1 - sparkle)), 255, 232, 150), 2.6f))
                {
                    for (int index = 0; index < 6; index++)
                    {
                        float starX = (index - 2.5f) * (14 + 10 * sparkle);
                        float starY = -57 - (37 + index % 3 * 16) * sparkle - (index % 2) * 12;
                        canvas.DrawLine(star, starX - 4, starY, starX + 4, starY);
                        canvas.DrawLine(star, starX, starY - 5, starX, starY + 5);
                    }
                }
            }
        }
        canvas.Restore(position);
    }

    private static void DrawSupervisorLimo(Graphics canvas, float seconds)
    {
        float arrival = Math.Min(1, seconds / 1.1f);
        arrival = 1 - (1 - arrival) * (1 - arrival);
        float departure = Math.Max(0, Math.Min(1, (seconds - 2.8f) / 1.7f));
        float x = -200 + 600 * arrival + 550 * departure * departure;
        GraphicsState position = canvas.Save();
        canvas.TranslateTransform(x, 98);
        using (var body = new SolidBrush(Color.FromArgb(42, 50, 66)))
        using (var roof = new SolidBrush(Color.FromArgb(60, 72, 89)))
        using (var glass = new SolidBrush(Color.FromArgb(147, 196, 208)))
        using (var trim = new Pen(Color.FromArgb(240, 210, 125), 2))
        using (var wheels = new SolidBrush(Color.FromArgb(24, 32, 44)))
        using (var hubs = new SolidBrush(Color.FromArgb(197, 214, 214)))
        using (var opening = new SolidBrush(Color.FromArgb(19, 27, 39)))
        using (var outline = new Pen(Color.FromArgb(26, 34, 48), 1.5f))
        using (var chrome = new Pen(Color.FromArgb(205, 220, 222), 1.5f) { StartCap = LineCap.Round })
        {
            using (var silhouette = new GraphicsPath())
            {
                silhouette.AddBezier(-104, -7, -103, -14, -90, -15, -68, -16);
                silhouette.AddBezier(-68, -16, -58, -30, -48, -32, -33, -32);
                silhouette.AddLine(-33, -32, 35, -32);
                silhouette.AddBezier(35, -32, 50, -32, 60, -20, 68, -16);
                silhouette.AddBezier(68, -16, 93, -15, 103, -12, 105, -5);
                silhouette.AddLine(105, -5, 105, 8);
                silhouette.AddBezier(105, 8, 105, 15, 97, 17, 87, 17);
                silhouette.AddLine(87, 17, -94, 17);
                silhouette.AddBezier(-94, 17, -104, 17, -107, 12, -107, 6);
                silhouette.CloseFigure();
                canvas.FillPath(body, silhouette);
                canvas.DrawPath(outline, silhouette);
            }
            using (var cabin = new GraphicsPath())
            {
                cabin.AddBezier(-60, -16, -52, -27, -45, -28, -32, -28);
                cabin.AddLine(-32, -28, 34, -28);
                cabin.AddBezier(34, -28, 45, -28, 54, -20, 58, -16);
                cabin.CloseFigure();
                canvas.FillPath(roof, cabin);
            }
            canvas.FillRectangle(glass, -42, -25, 31, 10);
            canvas.FillRectangle(glass, -5, -25, 29, 10);
            canvas.FillPolygon(glass, new[] { new PointF(29, -25), new PointF(39, -25), new PointF(50, -15), new PointF(29, -15) });
            canvas.DrawLine(trim, -100, 3, 100, 3);
            canvas.DrawLine(chrome, -95, 13, -82, 13);
            canvas.DrawLine(chrome, 80, 13, 100, 13);
            canvas.DrawLine(chrome, -56, -13, 54, -13);
            canvas.FillEllipse(hubs, 97, -7, 6, 5);
            canvas.FillEllipse(wheels, -78, 7, 23, 23);
            canvas.FillEllipse(wheels, 55, 7, 23, 23);
            canvas.FillEllipse(hubs, -71, 14, 9, 9);
            canvas.FillEllipse(hubs, 62, 14, 9, 9);
            float swing = Math.Min(Math.Max(0, (seconds - 1.1f) / 0.4f), Math.Max(0, (2.8f - seconds) / 0.4f));
            swing = Math.Min(1, swing);
            if (swing > 0)
            {
                canvas.FillRectangle(opening, -18, -24, 29, 38);
                float edge = 11 + 27 * swing;
                var door = new[] { new PointF(11, -24), new PointF(edge, -20 - 4 * swing),
                    new PointF(edge, 14 + 5 * swing), new PointF(11, 14) };
                canvas.FillPolygon(roof, door);
                canvas.DrawPolygon(outline, door);
                if (swing > 0.1f)
                    canvas.FillPolygon(glass, new[] { new PointF(13, -21), new PointF(edge - 2, -19 - 4 * swing),
                        new PointF(edge - 2, -10 - 3 * swing), new PointF(13, -11) });
                canvas.DrawLine(trim, 13, 3, edge - 2, 3 + 3 * swing);
                canvas.DrawLine(chrome, edge - 9, -5, edge - 4, -5);
            }
            else canvas.DrawLine(outline, -18, -14, -18, 13);
        }
        canvas.Restore(position);
    }

    private static void DrawCrown(Graphics canvas, float bodyHeight, int alpha)
    {
        float top = -bodyHeight / 2;
        using (var gold = new SolidBrush(Color.FromArgb(alpha, 255, 207, 72)))
        using (var jewel = new SolidBrush(Color.FromArgb(alpha, 230, 88, 104)))
        using (var outline = new Pen(Color.FromArgb(alpha, 165, 109, 37), 1.2f))
        {
            var points = new[]
            {
                new PointF(-11, top - 16), new PointF(-5, top - 10),
                new PointF(1, top - 20), new PointF(7, top - 10),
                new PointF(14, top - 16), new PointF(11, top), new PointF(-9, top)
            };
            canvas.FillPolygon(gold, points);
            canvas.DrawPolygon(outline, points);
            canvas.FillEllipse(jewel, -1, top - 7, 4, 4);
        }
    }

    private static void DrawIce(Graphics canvas, GraphicsPath bowl)
    {
        GraphicsState clipped = canvas.Save();
        canvas.SetClip(bowl, CombineMode.Intersect);
        using (var ice = new SolidBrush(Color.FromArgb(225, 207, 236, 245)))
        using (var edge = new Pen(Color.FromArgb(157, 201, 219), 3))
        using (var hole = new SolidBrush(Color.FromArgb(25, 75, 107)))
        {
            canvas.FillRectangle(ice, 145, 201, 510, 16);
            canvas.DrawLine(edge, 145, 217, 655, 217);
            canvas.FillEllipse(hole, 373, 200, 54, 17);
            canvas.DrawEllipse(edge, 373, 200, 54, 17);
        }
        canvas.Restore(clipped);
    }

    private static void DrawFisherman(Graphics canvas, bool winter, float progress)
    {
        GraphicsState position = canvas.Save();
        float walk = Math.Max(0, Math.Min(1, (progress * 6f - 4.7f) / 1.3f));
        canvas.TranslateTransform((winter ? -145 : 0) + 420 * walk, winter ? 50 : 0);
        using (var skin = new SolidBrush(Color.FromArgb(242, 190, 145)))
        using (var shirt = new SolidBrush(winter ? Color.FromArgb(211, 84, 76) : Color.FromArgb(231, 132, 86)))
        using (var overalls = new SolidBrush(Color.FromArgb(66, 113, 133)))
        using (var hat = new SolidBrush(Color.FromArgb(100, 126, 78)))
        using (var hatBand = new SolidBrush(Color.FromArgb(74, 92, 62)))
        using (var dark = new SolidBrush(DeepBlue))
        using (var detail = new Pen(Color.FromArgb(73, 83, 67), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var boots = new Pen(Color.FromArgb(55, 61, 57), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var rod = new Pen(Color.FromArgb(195, 150, 91), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var sleeve = new Pen(winter ? Color.FromArgb(211, 84, 76) : Color.FromArgb(231, 132, 86), 8) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            // Braced feet, a round jacket and blue overalls make the pose readable at a glance.
            float stride = walk > 0 ? 5 * (float)Math.Sin(progress * 6f * 12) : 0;
            canvas.DrawLine(boots, 615, 147, 608 + stride, 157);
            canvas.DrawLine(boots, 628, 147, 635 - stride, 157);
            canvas.FillEllipse(shirt, 606, 117, 31, 33);
            canvas.FillPie(overalls, 607, 124, 29, 27, 0, 180);
            canvas.FillRectangle(overalls, 615, 122, 13, 15);
            canvas.FillEllipse(skin, 610, 96, 23, 24);
            canvas.FillEllipse(skin, 607, 106, 6, 6); // nose, facing the fish
            canvas.FillEllipse(dark, 615, 105, 2.5f, 2.5f);
            canvas.DrawArc(detail, 614, 108, 8, 6, 15, 115);
            canvas.FillEllipse(hat, 604, 94, 35, 8);
            canvas.FillPie(hat, 610, 84, 24, 23, 180, 180);
            canvas.FillRectangle(hatBand, 610, 94, 23, 3);
            if (winter)
            {
                using (var knit = new SolidBrush(Color.FromArgb(211, 84, 76)))
                using (var snow = new SolidBrush(Color.FromArgb(245, 245, 235)))
                {
                    canvas.FillPie(knit, 609, 84, 25, 25, 180, 180);
                    canvas.FillRectangle(knit, 608, 93, 27, 6);
                    canvas.FillEllipse(snow, 619, 81, 6, 6);
                    canvas.FillRectangle(snow, 609, 96, 25, 3);
                }
            }
            canvas.DrawLine(sleeve, 611, 124, 602, 131);
            canvas.DrawLine(sleeve, 602, 131, 615, 133);
            canvas.DrawBezier(rod, 618, 131, 591, 111, 555, 86, 520, 104);
            canvas.FillEllipse(skin, 612, 128, 8, 8);
            canvas.DrawEllipse(detail, 619, 132, 7, 7); // little fishing reel
        }
        canvas.Restore(position);
    }

    private void DrawCostume(Graphics canvas, float bodyHeight, int alpha)
    {
        float top = -bodyHeight / 2;
        using (var dark = new SolidBrush(Color.FromArgb(alpha, 48, 47, 57)))
        using (var light = new SolidBrush(Color.FromArgb(alpha, 255, 242, 212)))
        using (var red = new SolidBrush(Color.FromArgb(alpha, 220, 65, 73)))
        using (var gold = new SolidBrush(Color.FromArgb(alpha, 255, 207, 89)))
        using (var pink = new SolidBrush(Color.FromArgb(alpha, 245, 136, 180)))
        {
            switch (season)
            {
                case Season.Winter:
                    canvas.FillPolygon(red, new[] { new PointF(-8, top + 2), new PointF(1, top - 22), new PointF(19, top + 2) });
                    canvas.FillRectangle(light, -10, top - 2, 31, 6);
                    canvas.FillEllipse(light, -3, top - 25, 8, 8);
                    break;
                case Season.Spring:
                    for (int petal = 0; petal < 5; petal++)
                    {
                        double angle = petal * Math.PI * 2 / 5;
                        canvas.FillEllipse(pink, 3 + 7 * (float)Math.Cos(angle) - 5, top - 9 + 7 * (float)Math.Sin(angle) - 5, 10, 10);
                    }
                    canvas.FillEllipse(gold, 0, top - 12, 7, 7);
                    break;
                case Season.Summer:
                    canvas.FillEllipse(gold, -16, top - 6, 40, 10);
                    canvas.FillPie(gold, -8, top - 19, 25, 25, 180, 180);
                    canvas.FillRectangle(red, -8, top - 8, 25, 4);
                    break;
                case Season.Fall:
                    canvas.FillRectangle(dark, -10, top - 20, 25, 21);
                    canvas.FillRectangle(dark, -15, top - 3, 35, 6);
                    canvas.FillRectangle(light, -10, top - 8, 25, 5);
                    canvas.FillRectangle(gold, -1, top - 10, 7, 8);
                    canvas.FillRectangle(dark, 1, top - 8, 3, 4);
                    break;
            }
        }
    }
}
