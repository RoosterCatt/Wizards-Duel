using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[U34] The backpack's Stats tab: level, maximum health, power pip chance and starting pips, then a row for each of the seven schools (damage, resist, accuracy, critical, block, pierce).
/// The screen only SHOWS <see cref="RunStats.For"/>, so every number a test expects is read off that same API (never a second formula), and the one place the test works a number by hand is
/// the bonus of a named piece (<c>gear.grand-frost-helm</c>: ice only, +0.09 ice damage, the file). The real popup is built and laid out; no window is shown.</summary>
public sealed class BackpackStatsTabTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string FrostHelm = "gear.grand-frost-helm";           // hat, ice only: +9% ice damage (the file; W2's RunStatsTests pins the same)
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only: max health 180, fire critical 24%

    /// <summary>An ice wizard on floor 2: level 50, wearing the plain universal set, with these pieces in the bag.</summary>
    private static Run Iced(params string[] bag) => Runs.New(7, "ice", 2, Pack) with { GearBag = bag };

    private static BackpackPopup OpenStats(Run run)
    {
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, Pack);
        Sta.Layout(popup, 1280, 720);
        return popup;
    }

    private static string Pct(double fraction) => BackpackPopup.Percent(fraction);

    private static RunSchoolStat Row(RunStats stats, string school) => stats.Schools.Single(r => r.School == school);

    private static IReadOnlyList<string> Cells(RunSchoolStat s) => new[] { Palette.SchoolName(s.School), Pct(s.Damage), Pct(s.Resist), Pct(s.Accuracy), Pct(s.Critical), Pct(s.Block), Pct(s.Pierce) };

    private static IReadOnlyList<string> Shown(BackpackPopup popup, string school) => popup.StatsTable.Single(r => r[0] == Palette.SchoolName(school));

    private static string[] TextsOf(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>().Select(t => t.Text).ToArray();

    [Fact]
    public void Stats_Tab_Exists_RendersAndShowsEveryNumberOfRunStats() => Sta.Run(() =>
    {
        var run = Iced(FrostHelm);
        var popup = OpenStats(run);
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);

        // The tab and its button: Gear, Stats, Deck, Settings, Save.
        string[] ids = Sta.Descendants(popup).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.StartsWith("BackpackTab_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "BackpackTab_Gear", "BackpackTab_Stats", "BackpackTab_Deck", "BackpackTab_Settings", "BackpackTab_Save" }, ids);

        // What is shown is what RunStats says: the four lead numbers, then the seven schools in the duel's order, six columns each.
        var stats = RunStats.For(run, Pack);
        Assert.Equal(new[] { ("Level", stats.Level.ToString()), ("Max health", stats.MaxHealth.ToString()), ("Power pip chance", Pct(stats.PowerPipChance)), ("Starting pips", stats.StartingPips.ToString()) }, popup.StatsSummary);
        Assert.Equal(new[] { "School", "Damage", "Resist", "Accuracy", "Critical", "Block", "Pierce" }, BackpackPopup.StatsColumns);
        Assert.Equal(DuelSetup.Schools.Count, popup.StatsTable.Count);
        for (int i = 0; i < DuelSetup.Schools.Count; i++)
        {
            Assert.Equal(DuelSetup.Schools[i], stats.Schools[i].School);
            Assert.Equal(Cells(stats.Schools[i]), popup.StatsTable[i]);
        }

        // ... and it is DRAWN: every word of the summary and of each row is in a text block of the page, in its row.
        var texts = TextsOf(popup);
        foreach (var (label, text) in popup.StatsSummary) { Assert.Contains(label, texts); Assert.Contains(text, texts); }
        foreach (string col in BackpackPopup.StatsColumns) Assert.Contains(col, texts);
        foreach (var s in stats.Schools)
        {
            var rowTexts = TextsOf(Sta.Descendants(popup).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == $"StatsRow_{s.School}"));
            Assert.Equal(Cells(s), rowTexts);
        }
        Assert.True(stats.MaxHealth > 0 && stats.Level == 50, $"level {stats.Level}, health {stats.MaxHealth}");   // a real wizard, not an empty table
    });

    [Fact]
    public void Stats_ASchoolPiece_RaisesItsSchoolsDamageOnly_AndTheOthersStay() => Sta.Run(() =>
    {
        var bare = RunStats.For(Iced(), Pack);
        var popup = OpenStats(Iced(FrostHelm));
        popup.Equip(FrostHelm);                       // the hat is swapped for the ice piece, through the Gear tab's own path
        popup.Show(BackpackPopup.Tab.Stats);

        // Ice damage rose by the piece's +0.09 (hand-worked from the file); every other school's damage did not move. Shown as whole percents.
        Assert.Equal(Pct(Row(bare, "ice").Damage + 0.09), Shown(popup, "ice")[1]);
        Assert.NotEqual(Pct(Row(bare, "ice").Damage), Shown(popup, "ice")[1]);
        foreach (string other in DuelSetup.Schools.Where(s => s != "ice"))
            Assert.Equal(Pct(Row(bare, other).Damage), Shown(popup, other)[1]);
        Assert.Equal(Cells(Row(RunStats.For(popup.Run, Pack), "ice")), Shown(popup, "ice"));
    });

    [Fact]
    public void Stats_ReadsTheRunAsItIsNow_AfterAPieceIsPutOn() => Sta.Run(() =>
    {
        var run = Runs.New(7, "fire", 2, Pack) with { GearBag = new[] { CinderHelm } };
        var popup = OpenStats(run);
        var before = RunStats.For(run, Pack);
        Assert.Equal(before.MaxHealth.ToString(), popup.StatsSummary.Single(s => s.Label == "Max health").Text);

        popup.Equip(CinderHelm);                      // +180 maximum health, +24% fire critical (the file)
        popup.Show(BackpackPopup.Tab.Stats);
        var after = RunStats.For(popup.Run, Pack);
        Assert.Equal(before.MaxHealth + 180, after.MaxHealth);
        Assert.Equal((before.MaxHealth + 180).ToString(), popup.StatsSummary.Single(s => s.Label == "Max health").Text);
        Assert.Equal(Pct(Row(before, "fire").Critical + 0.24), Shown(popup, "fire")[4]);
        Assert.Equal(Pct(Row(before, "ice").Critical), Shown(popup, "ice")[4]);
    });

    [Fact]
    public void Stats_ItsTabButton_ShowsTheTab_AndTheBoardHoldsTheTabsAndTheTable() => Sta.Run(() =>
    {
        var popup = new BackpackPopup(Iced(), PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, 1280, 720);
        var button = Sta.Descendants(popup).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == "BackpackTab_Stats");
        button.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Sta.Layout(popup, 1280, 720);

        // Five tabs and Close, and the widest table row, lie inside the board (its 720 less the 26 of padding each side).
        var board = (FrameworkElement)popup.Children[0];
        Assert.Equal(720, board.ActualWidth, 1);
        double Right(FrameworkElement e) => e.TransformToAncestor(board).TransformBounds(new Rect(e.RenderSize)).Right;
        double inner = board.ActualWidth - 26;
        var close = Sta.Descendants(popup).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == "BackpackClose");
        Assert.True(Right(close) <= inner, $"Close ends at {Right(close):0}, the board's inside ends at {inner:0}");
        foreach (var row in Sta.Descendants(popup).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).StartsWith("StatsRow_", StringComparison.Ordinal)))
            Assert.True(Right((FrameworkElement)row.Parent) <= inner, $"{AutomationProperties.GetAutomationId(row)} ends at {Right((FrameworkElement)row.Parent):0}");

        // The tab is no place for mana or for another game's name.
        string all = string.Join("|", TextsOf(popup));
        Assert.DoesNotContain("mana", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Wizard101", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("W101", all, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void Stats_OnTheMap_TheBackpackOpensOnTheStatsTab() => Sta.Run(() =>
    {
        var map = new RunMapPage(Iced(), PlaySpeed.Normal, Pack);
        map.OpenBackpack(BackpackPopup.Tab.Stats);
        Assert.NotNull(map.Popup);
        Assert.Equal(BackpackPopup.Tab.Stats, map.Popup!.Shown);
        Assert.Equal(DuelSetup.Schools.Count, map.Popup.StatsTable.Count);
    });
}
