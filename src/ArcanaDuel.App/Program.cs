using System.IO;
using System.Windows;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            // --old-look: every screen as it was before 0.8.5. The commands that take pictures wait for every one.
            ArcanaDuel.Art.NewLook.On = !args.Contains("--old-look");
            ArcanaDuel.Art.NewLook.Wait = args.Any(a => a is "--shot" or "--cardsheet" or "--figuresheet" or "--gearsheet" or "--contactsheets");

            if (Flag(args, "--shot") is { } shotIndex)
            {
                string folder = shotIndex + 1 < args.Length ? args[shotIndex + 1] : Path.Combine(Environment.CurrentDirectory, "shots");
                if (Flag(args, "--only") is { } only && only + 1 < args.Length) Ui.ShotStates.Only = new System.Text.RegularExpressions.Regex(args[only + 1]);
                return Shots.Run(folder);
            }

            if (Flag(args, "--figuresheet") is { } figIndex)
                return Ui.FigureSheet.Run(figIndex + 1 < args.Length ? args[figIndex + 1] : Path.Combine(Environment.CurrentDirectory, "sheets"));

            if (Flag(args, "--gearsheet") is { } gearIndex)
                return Ui.GearSheet.Run(gearIndex + 1 < args.Length ? args[gearIndex + 1] : Path.Combine(Environment.CurrentDirectory, "sheets"), gearIndex + 2 < args.Length && int.TryParse(args[gearIndex + 2], out int few) ? few : 0);

            if (Flag(args, "--cardsheet") is { } cardIndex)
                return Ui.CardSheet.Run(cardIndex + 1 < args.Length ? args[cardIndex + 1] : Path.Combine(Environment.CurrentDirectory, "sheets"),
                    cardIndex + 2 < args.Length && int.TryParse(args[cardIndex + 2], out int newest) ? newest : 0);

            if (Flag(args, "--contactsheets") is { } contactIndex)
                return Ui.ContactSheet.Run(contactIndex + 1 < args.Length ? args[contactIndex + 1] : Path.Combine(Environment.CurrentDirectory, "sheets"));

            if (Flag(args, "--sounds") is { } soundIndex)
            {
                ArcanaDuel.Play.Sound.SoundBook.UseRecordings(typeof(Program).Assembly);
                ArcanaDuel.Play.Sound.WavFile.WriteAll(soundIndex + 1 < args.Length ? args[soundIndex + 1] : Path.Combine(Environment.CurrentDirectory, "sounds"));
                return 0;
            }

            if (Flag(args, "--autoplay") is { } autoIndex)
                return Autoplay(autoIndex + 1 < args.Length ? args[autoIndex + 1] : null);

            Ahead.OfOtherPrograms();
            Sound.Sounds.TurnOn();
            ArcanaDuel.Play.Net.NetLog.Shared.TurnOn(AppPaths.ConnectionLog, $"Wizard's Duel {AppVersions.Of(typeof(Program).Assembly)}, Windows");
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            Ui.Sketch.Install(app.Resources);
            var window = new MainWindow(title: true);
            app.Run(window);
            return 0;
        }
        catch (Exception ex)
        {
            AppPaths.LogError("startup", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int? Flag(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 ? i : null;
    }

    /// <summary>Plays a whole duel with the sensible auto-player and exits 0 when it ends (1 on an error).</summary>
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
            AppPaths.LogError("--autoplay", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
