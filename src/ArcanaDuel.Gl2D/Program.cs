using System.Diagnostics;
using System.Runtime.InteropServices;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D;

/// <summary>
/// The 2D game drawn through our own OpenGL engine, the Linux version. It opens a window and walks the pages of the game (<see cref="AppRouter"/>: title, sign in, start, a duel
/// against the computer, its end) with sound and music; Esc on the title or the window's close button ends it. <c>--autoplay [seed]</c> plays a whole duel with no window and no
/// sound and prints how it ended. <c>--shot &lt;folder&gt;</c> draws the duel states (<see cref="DuelShots"/>) and the pages around the duel (<see cref="PageShots"/>) off screen into <c>&lt;name&gt;_&lt;w&gt;x&lt;h&gt;.png</c>.
/// <c>--check</c> opens a small window, paints it, reads a pixel back and writes what it found to
/// <c>WizardsDuelGL-check.txt</c>: the file a tester sends back. Exit 0 when the pixel is right.
/// </summary>
public static class Program
{
    /// <summary>The parchment of the menus (<c>Sketch.Parchment</c>, #ead8a6).</summary>
    public static readonly (byte R, byte G, byte B) Parchment = (0xea, 0xd8, 0xa6);

    internal static string Version => AppVersions.Of(typeof(Program).Assembly) is { Length: > 0 } label ? label : "?";   // 0.8.4.3.1: the informational version, not the 4-number one

    public static int Main(string[] args)
    {
        bool check = args.Contains("--check"), shot = args.Contains("--shot");
        // --old-look: every screen as it was before 0.8.5. The commands that take pictures wait for every one.
        ArcanaDuel.Art.NewLook.On = !args.Contains("--old-look");
        ArcanaDuel.Art.NewLook.Wait = shot || args.Any(a => a is "--deepshot" or "--deepfilm" or "--cardsheet" or "--gearsheet" or "--figuresheet" or "--chromesheet" or "--signsheet");
        try
        {
            if (Flag(args, "--cardsheet") is { } cardAt)
                return Ui.CardSheet.Run(SheetFolder(args, cardAt), cardAt + 2 < args.Length && int.TryParse(args[cardAt + 2], out int n) ? n : 0);
            if (Flag(args, "--gearsheet") is { } gearAt)
                return Ui.GearSheet.Run(SheetFolder(args, gearAt), gearAt + 2 < args.Length && int.TryParse(args[gearAt + 2], out int few) ? few : 0);
            if (Flag(args, "--figuresheet") is { } figAt)
                return Ui.FigureSheet.Run(SheetFolder(args, figAt));
            if (Flag(args, "--chromesheet") is { } chromeAt)
                return Ui.ChromeSheet.Run(SheetFolder(args, chromeAt));
            if (Flag(args, "--deepfilm") is { } filmAt)
                return DeepFilm.Run(SheetFolder(args, filmAt), filmAt + 2 < args.Length && double.TryParse(args[filmAt + 2], out double long1) ? long1 : 9, filmAt + 3 < args.Length && !args[filmAt + 3].StartsWith("--") ? args[filmAt + 3] : null);
            if (Flag(args, "--deepshot") is { } deepAt)
                return DeepShots(SheetFolder(args, deepAt), deepAt + 2 < args.Length && !args[deepAt + 2].StartsWith("--") ? args[deepAt + 2] : "", args.Contains("--large"));
            if (Flag(args, "--signsheet") is { } signAt)
                return Ui.SignSheet.Run(SheetFolder(args, signAt));
            if (Flag(args, "--autoplay") is { } autoAt)
                return Autoplay(autoAt + 1 < args.Length ? args[autoAt + 1] : null);
            return shot ? Shot(args) : check ? Check() : Run();
        }
        catch (Exception e)
        {
            string text = $"Wizard's Duel {Version} could not start.\n{Describe()}\n\n{e}\n";
            Console.Error.WriteLine(text);
            string? file = WriteBeside(check ? "WizardsDuelGL-check.txt" : "WizardsDuelGL-error.txt", text);
            if (file != null) Console.Error.WriteLine($"Written to {file}");
            return 2;
        }
    }

    /// <summary>The live window: the pages of the game (<see cref="AppRouter"/>) on the felt of the screens, with sound. Ends when the player quits or closes the window.</summary>
    private static int Run()
    {
        ArcanaDuel.Play.Ahead.OfOtherPrograms();
        // Career mode is walked in three dimensions (user, 2026-12-27). --flat: as it was. Only the test program has saves of its own.
        bool deep = ArcanaDuel.Play.Careers.CareerWalk.Deep = !Environment.GetCommandLineArgs().Contains("--flat");
        string? test = GlAppPaths.TestFolderOf(Environment.ProcessPath);
        ArcanaDuel.Play.GameModes.WithLanes = true;       // Monster Duels: its pages are only in this version
        if (Clipboard.Works) ArcanaDuel.App.Logic.Career.CareerWorld.TakeAlong = Clipboard.Put;
        if (test is not null) GlAppPaths.UseTestFolder(test);
        using var window = GameWindow.Open($"Wizard's Duel {Version}{(test is null ? "" : $", {test["WizardsDuel ".Length..]}")}", 1280, 720);
        using var canvas = new Canvas2D(window.Width, window.Height); // disposed before the window (declared after it)
        var router = new AppRouter(version: Version);   // before the sound: it sets the volumes the player chose
        GlSounds.TurnOn();                              // only here: tests, --shot and --autoplay stay silent
        ArcanaDuel.Play.Net.NetLog.Shared.TurnOn(Ui.GlAppPaths.ConnectionLog, $"Wizard's Duel {Version}, {(OperatingSystem.IsLinux() ? "Linux" : "Windows, OpenGL")}");
        var events = new List<WindowEvent>();
        var clock = Stopwatch.StartNew();
        var frame = Stopwatch.StartNew();
        while (window.IsOpen && !router.QuitRequested)
        {
            events.Clear();
            window.PollEvents(events);
            foreach (var e in events)
            {
                if (e.Kind == WindowEventKind.Resized)
                {
                    if (e.X > 0 && e.Y > 0) canvas.Resize(e.X, e.Y);
                    else continue; // minimised: keep the old size
                }
                router.Dispatch(e);
            }
            window.PointerHidden = router.Host.PointerHidden;
            router.Tick(Math.Min(frame.Elapsed.TotalSeconds, 0.1));
            frame.Restart();

            router.Render(canvas);
            canvas.Flush();
            window.Present();
            KeepPace(clock);
        }
        router.SaveAndClose(window.Width, window.Height);
        return 0;
    }

    /// <summary><c>--deepshot &lt;folder&gt; [pattern]</c>: the places of career mode in three dimensions.</summary>
    private static int DeepShots(string folder, string only, bool large)
    {
        ArcanaDuel.Play.Careers.CareerWalk.Deep = true;
        Directory.CreateDirectory(folder);
        var (w, h) = large ? (2560, 1080) : (1280, 720);
        foreach (var (name, page) in only.StartsWith("^lanes", StringComparison.Ordinal) ? LaneShots.All(only) : ArcanaDuel.App.Logic.Career.CareerShots.Decks().Concat(only.StartsWith("^deck", StringComparison.Ordinal) ? [] : ArcanaDuel.App.Logic.Career.CareerShots.Deep(() => new DeepLook())).Where(p => System.Text.RegularExpressions.Regex.IsMatch(p.Name, only)))
        {
            var watch = Stopwatch.StartNew();
            if (page is LanePage { IsOnline: true })          // the monsters take their places when the width is known
            {
                ChromeSheet.Render(new CareerView(page), w, h);
                for (int i = 0; i < 20; i++) page.Tick(.05);
            }
            else if (page.Kit.MouseX >= 0)                    // the mouse rests on something
                for (int i = 0; i < 30; i++) { if (i % 6 == 0) ChromeSheet.Render(new CareerView(page), w, h); page.Tick(.05); }
            ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"{name}.png"), ChromeSheet.Render(new CareerView(page), w, h), w, h);
            Console.WriteLine($"{name}: {watch.ElapsedMilliseconds} ms, {((page as ArcanaDuel.App.Logic.Career.CareerWorld)?.Look as DeepLook)?.Drawn} cut-outs");
        }
        if (only.StartsWith("^lanes", StringComparison.Ordinal))
            foreach (var (name, page) in LaneShots.Lobbies(only)) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"{name}.png"), ChromeSheet.Render(page, w, h), w, h);
        return 0;
    }

    /// <summary>
    /// <c>--shot &lt;folder&gt;</c>: draw the duel states and the end screen (<see cref="DuelShots"/>) and then the pages (<see cref="PageShots"/>) off screen (no window, no sound)
    /// at 1280x720, 1920x1080 and 2560x1040, into the folder, made if it is missing. Prints how many and the folder.
    /// </summary>
    private static int Shot(string[] args)
    {
        int at = Array.IndexOf(args, "--shot");
        if (at < 0 || at + 1 >= args.Length)
        {
            Console.Error.WriteLine("Usage: WizardsDuelGL --shot <folder>");
            return 64;
        }
        string folder = Path.GetFullPath(args[at + 1]);
        if (Array.IndexOf(args, "--only") is >= 0 and var only && only + 1 < args.Length) ArcanaDuel.App.Ui.ShotStates.Only = new System.Text.RegularExpressions.Regex(args[only + 1]);
        try
        {
            var files = (ArcanaDuel.App.Ui.ShotStates.OnlyCareer ? Array.Empty<string>() : DuelShots.Write(folder)).Concat(PageShots.Write(folder)).ToList();
            Console.WriteLine($"Wrote {files.Count} shots to {folder}");
            return 0;
        }
        catch (Exception ex)
        {
            GlAppPaths.LogError("--shot", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>Plays a whole duel with the sensible auto-player (no window, no sound) and exits 0 when it ends (1 on an error).</summary>
    private static int Autoplay(string? seedArg)
    {
        int? seed = int.TryParse(seedArg, out var s) ? s : null;
        var choices = new DuelChoices { Seed = seed, Format = DuelFormat.PvE, SideSize = 1 };
        using var session = DuelSession.Start(SampleContent.StarterPack, choices);
        try
        {
            var auto = new AutoPlayer(session, AutoPlayer.Policy.Sensible, seed ?? Environment.TickCount);
            var over = auto.Run(TimeSpan.FromSeconds(60));
            string winner = over.Winner switch { 0 => "your side", 1 => "the other side", _ => "a draw" };
            Console.WriteLine($"Duel over after {over.Rounds} rounds (seed {session.Seed}): {winner} won.");
            return 0;
        }
        catch (Exception ex)
        {
            GlAppPaths.LogError("--autoplay", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int Check()
    {
        const int width = 640, height = 360;
        using var window = GameWindow.Open($"Wizard's Duel {Version} check", width, height);
        var events = new List<WindowEvent>();
        var clock = Stopwatch.StartNew();
        for (int frame = 0; frame < 45 && window.IsOpen; frame++) // about 3/4 of a second, so the window is surely up
        {
            events.Clear();
            window.PollEvents(events);
            GlScreen.Clear(Parchment.R, Parchment.G, Parchment.B, window.Width, window.Height);
            window.Present();
            KeepPace(clock);
        }

        GlScreen.Clear(Parchment.R, Parchment.G, Parchment.B, window.Width, window.Height);
        var pixel = GlScreen.ReadPixel(window.Width / 2, window.Height / 2);
        window.Present();
        bool right = Near(pixel.R, Parchment.R) && Near(pixel.G, Parchment.G) && Near(pixel.B, Parchment.B);

        string report =
            $"Wizard's Duel {Version} check\n" +
            $"{Describe()}\n" +
            $"Window: {window.Kind}, {window.Width} x {window.Height}\n" +
            $"OpenGL: {GlScreen.Version}\n" +
            $"Renderer: {GlScreen.Renderer} ({GlScreen.Vendor})\n" +
            $"Painted parchment #{Parchment.R:x2}{Parchment.G:x2}{Parchment.B:x2}, read back #{pixel.R:x2}{pixel.G:x2}{pixel.B:x2}\n" +
            (right ? "Result: OK, the window opens and paints.\n" : "Result: WRONG COLOUR, the window opened but did not paint right.\n");
        Console.Write(report);
        string? file = WriteBeside("WizardsDuelGL-check.txt", report);
        if (file != null) Console.WriteLine($"Written to {file}");
        return right ? 0 : 1;
    }

    /// <summary>The index of a flag in the arguments, or null when it is absent.</summary>
    private static int? Flag(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at < 0 ? null : at;
    }

    /// <summary>The folder argument after a sheet flag, made absolute; a "sheets" folder beside the current directory when none is given.</summary>
    private static string SheetFolder(string[] args, int flagAt)
        => Path.GetFullPath(flagAt + 1 < args.Length && !args[flagAt + 1].StartsWith("--") ? args[flagAt + 1] : Path.Combine(Environment.CurrentDirectory, "sheets"));

    private static bool Near(byte a, byte b) => Math.Abs(a - b) <= 2;

    private static string Describe() =>
        $"System: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), .NET {Environment.Version}" +
        (OperatingSystem.IsLinux()
            ? $"\nDesktop: {Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "?"}, DISPLAY={Environment.GetEnvironmentVariable("DISPLAY") ?? "(none)"}"
            : "");

    /// <summary>Sixty pictures a second at most, also when the driver does not wait for the screen.</summary>
    private static void KeepPace(Stopwatch clock)
    {
        const double frame = 1000.0 / 60;
        double left = frame - clock.Elapsed.TotalMilliseconds;
        if (left > 1) Thread.Sleep((int)left);
        clock.Restart();
    }

    /// <summary>Write a file next to the program, or in the current folder when that one can not be written. Null when neither works.</summary>
    private static string? WriteBeside(string name, string text)
    {
        foreach (string folder in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            try
            {
                string path = Path.Combine(folder, name);
                File.WriteAllText(path, text);
                return path;
            }
            catch (Exception) { }
        }
        return null;
    }
}
