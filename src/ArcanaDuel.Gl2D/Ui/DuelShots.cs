using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// <c>--shot &lt;folder&gt;</c>: the fixed set of duel pictures of the WPF game (<c>Shots.Run</c>), drawn through Gl2D. Every crafted state of <see cref="ShotStates"/> goes through
/// <see cref="DuelScreen.ShowSnapshot"/> and the end screen is shown for a won duel, each at 1280x720, 1920x1080 and 2560x1040, written as <c>&lt;name&gt;_&lt;w&gt;x&lt;h&gt;.png</c>.
/// Off screen through <see cref="Draw2DSurface"/> (its own hidden GL context: do not call while a window's context is current). Silent: nothing here turns the sound on.
/// </summary>
public static class DuelShots
{
    public static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };

    /// <summary>The names of the pictures (without size and extension), in the order they are written.</summary>
    public static IEnumerable<string> Names()
    {
        foreach (var shot in ShotStates.All()) yield return shot.Name;
        yield return "end-screen";
        foreach (string name in C3Names) yield return name;
    }

    /// <summary>The 0.8.4.1 C3 pictures that are no crafted <see cref="ShotStates"/>: the end screen with the battle report (item 10a), the held
    /// pick with Take back and NO Confirm (items 12, 12a / U32: a team battle has no Confirm step — the host locks the side), and the speed-vote
    /// prompt (item 9a).</summary>
    public static readonly IReadOnlyList<string> C3Names = new[] { "end-screen-report", "duel-take-back", "duel-speed-vote", "duel-speed-pick", "duel-friend-stats" };

    /// <summary>Draws every picture at every size into <paramref name="folder"/> (made if it is missing); returns the files written. A test may pass fewer sizes.</summary>
    public static IReadOnlyList<string> Write(string folder, IReadOnlyList<(int W, int H)>? sizes = null)
    {
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        foreach (var (w, h) in sizes ?? Sizes)
        {
            foreach (var shot in ShotStates.All())
                Add(() => Snapshot(shot), w, h, Path.Combine(folder, $"{shot.Name}_{w}x{h}.png"));
            Add(() => End(), w, h, Path.Combine(folder, $"end-screen_{w}x{h}.png"));
        }
        var (reportOver, report) = PlayForReport();
        var heldView = PlayToHeld();
        var friend = ShotStates.FriendStats();
        foreach (var (w, h) in sizes ?? Sizes)
        {
            Add(() => EndWithReport(reportOver, report), w, h, Path.Combine(folder, $"end-screen-report_{w}x{h}.png"));
            Add(() => Held(heldView), w, h, Path.Combine(folder, $"duel-take-back_{w}x{h}.png"));
            Add(() => SpeedVote(heldView), w, h, Path.Combine(folder, $"duel-speed-vote_{w}x{h}.png"));
            Add(() => SpeedPick(heldView), w, h, Path.Combine(folder, $"duel-speed-pick_{w}x{h}.png"));
            Add(() => FriendStats(friend), w, h, Path.Combine(folder, $"duel-friend-stats_{w}x{h}.png"));
        }
        return files;

        void Add(Func<Element> screen, int w, int h, string path)
        {
            if (ShotStates.Wanted(Path.GetFileNameWithoutExtension(path))) files.Add(Save(Render(screen(), w, h), w, h, path));
        }
    }

    /// <summary>The end screen of a duel with the post-duel report over the stage (item 10a).</summary>
    internal static EndScreen EndWithReport(DuelStep.DuelOver over, BattleReport report) => EndScene.WithCircle(new EndScreen(over, report: report, pack: SampleContent.StarterPack));

    /// <summary>A duel where the person's pick is held (items 12, 12a / U32): the teammates' picks already on their plates, the person's own with
    /// Take back only and NO Confirm (a team battle has no Confirm step; the host locks the side). Single-player never holds (its pick commits at once).</summary>
    internal static DuelScreen Held(DuelView view)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null, held: true);
        return screen;
    }

    /// <summary>A running duel with the speed-vote prompt another person's proposal shows (item 9a); it does not pause or cover the duel.</summary>
    internal static DuelScreen SpeedVote(DuelView view)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: false, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
        screen.AskSpeed("Mira Stormscale", PlaySpeed.Fast);
        return screen;
    }

    /// <summary>The vote at the start of a duel whose players show it at different speeds: the duel waits under it.</summary>
    internal static DuelScreen SpeedPick(DuelView view)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, yourTurn: false, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
        screen.AskSpeeds(ShotStates.Speeds, 14);
        screen.SpeedChoice.Pick(PlaySpeed.Fast);
        return screen;
    }

    /// <summary>The numbers of a friend over the duel, as a click on their name shows them.</summary>
    internal static DuelScreen FriendStats((DuelView View, WizardView Friend, ArcanaDuel.Play.Roguelike.RunStats Stats) friend)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(friend.View, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
        screen.ShowStats(friend.Friend, friend.Stats);
        return screen;
    }

    /// <summary>Plays a short seeded PvE duel to the end for a real <see cref="BattleReport"/> and its last step.</summary>
    internal static (DuelStep.DuelOver Over, BattleReport Report) PlayForReport()
    {
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy });
        var report = new BattleReport();
        DuelStep.DuelOver? over = null;
        new AutoPlayer(session, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(25), step =>
        {
            report.Add(step);
            if (step is DuelStep.DuelOver o) over = o;
        });
        return (over!, report);
    }

    /// <summary>Drives a single-player PvE 2 against 2 to the person's first turn and holds a pick (item 12): the computer ally's plan is already on its plate (item 12a).</summary>
    internal static DuelView PlayToHeld()
    {
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!session.IsChoosing && sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            var s = session.TryTake();
            if (s is not null) session.Finished(s); else Thread.Sleep(5);
        }
        var view = session.View;
        var card = view.Hand.FirstOrDefault(c => c.CanPay && c.Spell.Mode == TargetMode.SingleEnemy && Targeting.For(view, c).Choices.Count > 0);
        if (card is not null) session.Cast(card.Id, Targeting.For(view, card).Choices[0]); else session.Pass();
        sw.Restart();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            var s = session.TryTake();
            if (s is not null) session.Finished(s);
            else { if (card is null || session.View.Plans.Any(p => p.Seat == session.View.Player.Seat)) break; Thread.Sleep(5); }
        }
        return session.View;
    }

    /// <summary>A screen showing a crafted state, as the WPF <c>--shot</c> does (normal speed, no session).</summary>
    internal static DuelScreen Snapshot(ShotStates.Shot shot)
    {
        var screen = new DuelScreen();
        screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
        return screen;
    }

    /// <summary>The end screen of a duel won in seven rounds.</summary>
    public static EndScreen End()
    {
        var view = ShotStates.Fresh1v1().View;
        return EndScene.WithCircle(new EndScreen(new DuelStep.DuelOver(Winner: 0, Rounds: 7, Fled: false) { Before = view, After = view }));
    }

    /// <summary>Lays a page out at a size and draws it on the felt: top-down straight-alpha RGBA.</summary>
    public static byte[] Render(Element page, int width, int height) => ChromeSheet.Render(page, width, height);

    private static string Save(byte[] rgba, int width, int height, string path)
    {
        PngWriter.WriteFile(path, rgba, width, height);
        return path;
    }
}
