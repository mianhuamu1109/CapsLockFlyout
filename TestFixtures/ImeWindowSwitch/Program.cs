using FluentFlyoutWPF.CapsFlyout;

internal static partial class Program
{
    private static int _checks;
    private static void Check(bool passed, string name)
    {
        _checks++;
        if (!passed) throw new InvalidOperationException("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }

    private static InputMethodSnapshot Chinese(nint window, bool native = true, nint focus = 100) =>
        new(window, focus, 0x804, true, native ? 1u : 0u);
    private static InputMethodSnapshot UnknownChinese(nint window, nint focus = 100) =>
        new(window, focus, 0x804, null, null);
    private static InputMethodSnapshot English(nint window) => new(window, 100, 0x409, false, 0);
    private static InputMethodSnapshot Japanese(nint window, uint mode = 1, bool open = true) =>
        new(window, 100, 0x411, open, mode);

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            if (args.Length == 2 && args[0] == "--editor")
            {
                Application.Run(new LiveEditor(args[1]));
                return 0;
            }
            RunSequenceTests();
            RunExclusionTests();
            RunPackageTests();
            if (args.Contains("--catalog")) RunCatalogTests(args.Contains("--require-photos"));
            if (args.Contains("--live")) RunLiveTests();
            Console.WriteLine($"All {_checks} checks passed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void RunSequenceTests()
    {
        var tracker = new InputMethodChangeTracker();
        Check(!tracker.Observe(1, Chinese(1), 0), "Startup baseline is silent");
        Check(!tracker.Observe(1, Chinese(1, false), 120), "Startup settling only updates baseline");
        Check(!tracker.Observe(1, Chinese(1, false), 1000), "End of one-second quiet period has no replay");
        Check(tracker.Observe(1, Chinese(1), 1020), "Chinese change within stable window is shown");
        var epochA = tracker.Epoch;
        Check(tracker.IsCurrent(epochA, 1, 1020), "Current notification is accepted");

        Check(!tracker.Observe(2, English(2), 1100), "Switch to English window is silent");
        Check(!tracker.IsCurrent(epochA, 1, 1101), "Old window notification is rejected");
        Check(!tracker.Observe(2, Chinese(2), 1220), "Delayed automatic language restore is silent");
        Check(!tracker.Observe(2, Chinese(2, false), 1340), "Delayed mode restore is also silent");
        Check(!tracker.Observe(2, Chinese(2, false), 2099), "No notification just before one-second deadline");
        Check(!tracker.Observe(2, Chinese(2, false), 2100), "Deadline does not replay restored mode");
        Check(tracker.Observe(2, Chinese(2), 2101), "First real mode change after deadline is shown");
        Check(tracker.Observe(2, Japanese(2), 2220), "Language change in stable window is shown");
        Check(tracker.Observe(2, Japanese(2, 3), 2340), "Japanese katakana change is shown");
        Check(tracker.Observe(2, Japanese(2, 0, false), 2460), "Japanese direct-input change is shown");
        Check(!tracker.Observe(2, Japanese(2, 0, false), 2580), "Unchanged state stays silent");

        Check(!tracker.Observe(1, Chinese(1), 2700), "Returning to earlier window is silent");
        Check(!tracker.IsCurrent(epochA, 1, 3200), "Old queued notification stays invalid after return");
        Check(!tracker.Observe(1, Chinese(1), 3700), "Returning window baseline is not replayed");
        var epochBeforeFocus = tracker.Epoch;
        Check(!tracker.Observe(1, Chinese(1, true, 200), 3820), "Child focus change alone is silent");
        Check(tracker.Epoch == epochBeforeFocus, "Child focus does not restart window quiet interval");
        Check(tracker.Observe(1, Chinese(1, false, 200), 3821), "Child focus does not suppress later mode change");

        Check(!tracker.Observe(3, default, 3900), "Window switch with invalid query is silent");
        Check(!tracker.Observe(3, Japanese(3), 4100), "First valid state during quiet period is baseline");
        Check(!tracker.Observe(3, Japanese(3, 3), 4899), "Last-moment restore before quiet deadline is silent");
        Check(!tracker.Observe(3, Japanese(3, 3), 4900), "Restored Japanese state is not replayed");
        Check(tracker.Observe(3, Japanese(3), 4901), "Japanese mode changes resume afterwards");

        Check(!tracker.Observe(3, default, 5020), "Invalid query does not display");
        Check(!tracker.Observe(3, Japanese(3, 3), 5140), "Recovery from invalid query rebuilds baseline");
        Check(tracker.Observe(3, Japanese(3), 5260), "Recovery does not permanently suppress changes");
        Check(!tracker.Observe(3, Japanese(3, 3), 5380, true), "Session reset is silent");
        Check(!tracker.Observe(3, Japanese(3, 0, false), 5500, true), "Session quiet period updates baseline");
        Check(!tracker.Observe(3, Japanese(3, 0, false), 5620), "Session resume does not replay baseline");

        Check(!tracker.Observe(4, Chinese(3), 5740), "Snapshot from another foreground is rejected");
        Check(!tracker.Observe(4, Chinese(4), 6740), "Cross-window query recovery is baseline only");
        Check(tracker.Observe(4, Chinese(4, false), 6860), "Cross-window recovery resumes notifications");
        Check(!tracker.Observe(0, default, 6980), "No foreground is silent");
        Check(!tracker.Observe(4, Chinese(4), 7100), "Foreground recovery starts new quiet period");
        Check(!tracker.IsCurrent(tracker.Epoch, 4, 8099), "Queued display blocked until one-second deadline");
        Check(!tracker.Observe(4, Chinese(4), 8100), "Foreground recovery has no deferred popup");

        var rapid = new InputMethodChangeTracker();
        var allSilent = true;
        for (var i = 0; i < 1000; i++)
        {
            nint target = (i % 2) + 1;
            allSilent &= !rapid.Observe(target, i % 2 == 0 ? Chinese(target) : English(target), i * 120);
        }
        Check(allSilent, "1000 rapid alternating window switches stay silent");
        Check(!rapid.Observe(2, English(2), 120400), "Rapid switching stops without replay");
        Check(rapid.Observe(2, Chinese(2), 121000), "Normal switching resumes after rapid foreground changes");

        var unknown = new InputMethodChangeTracker();
        Check(!unknown.Observe(9, Chinese(9), 0), "Known state establishes a silent baseline");
        Check(!unknown.Observe(9, Chinese(9), 1000), "Known baseline survives the quiet deadline");
        Check(!unknown.Observe(9, UnknownChinese(9), 1120), "Unknown mode is never displayed");
        Check(!unknown.Observe(9, Chinese(9), 1240), "Recovery to the previous known mode stays silent");
        Check(!unknown.Observe(9, UnknownChinese(9), 1360), "Repeated unknown mode remains silent");
        Check(unknown.Observe(9, Chinese(9, false), 1480), "A different known mode after unknown is displayed");

        var startsUnknown = new InputMethodChangeTracker();
        Check(!startsUnknown.Observe(10, UnknownChinese(10), 0), "Startup unknown mode is ignored");
        Check(!startsUnknown.Observe(10, UnknownChinese(10), 1000), "Unknown mode cannot become a baseline");
        Check(!startsUnknown.Observe(10, Chinese(10), 1120), "First known mode after unknown becomes the baseline");
        Check(startsUnknown.Observe(10, Chinese(10, false), 1240), "Changes resume after the first known baseline");
    }
}
