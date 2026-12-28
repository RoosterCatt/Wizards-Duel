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
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only: max health 180, fire critical rating 24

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

    private static IReadOnlyList<string> Cells(RunSchoolStat s) => new[] { Palette.SchoolName(s.School), Pct(s.Damage), Pct(s.Resist), Pct(s.Accuracy), s.CriticalText, s.BlockText, Pct(s.Pierce) };

    private static IReadOnlyList<string> Shown(BackpackPopup popup, string school) => popup.StatsTable.Single(r => r[0] == Palette.SchoolName(school));

    private static string[] TextsOf(DependencyObject root) => Sta.Words(root).ToArray();

    [Fact]
    public void Stats_Tab_Exists_RendersAndShowsEveryNumberOfRunStats() => Sta.Run(() =>
    {
        var run = Iced(FrostHelm);
        var popup = OpenStats(run);
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);

        // The tab and its button: Gear, Stats, Deck, Settings, Save (the new page puts the open one on last, so that it lies in front).
        string[] ids = Sta.Descendants(popup).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.StartsWith("BackpackTab_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "BackpackTab_Gear", "BackpackTab_Stats", "BackpackTab_Deck", "BackpackTab_Settings", "BackpackTab_Save" }.Order(), ids.Order());

        // What is shown is what RunStats says: the four lead numbers, then the seven schools in the duel's order, six columns each.
        var stats = RunStats.For(run, Pack);
        Assert.Equal(new[] { ("Level", stats.Level.ToString()), ("Max health", stats.MaxHealth.ToString()), ("Max mana", stats.MaxMana.ToString()), ("Power pip chance", Pct(stats.PowerPipChance)), ("Starting pips", stats.StartingPips.ToString()) }, popup.StatsSummary);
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
        foreach (string col in BackpackPopup.StatsColumns.Skip(ArcanaDuel.Art.NewLook.On ? 1 : 0)) Assert.Contains(col, texts);
        foreach (var s in stats.Schools)
        {
            var row = Sta.Descendants(popup).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == $"StatsRow_{s.School}");
            var rowTexts = ArcanaDuel.Art.NewLook.On ? Sta.Said(row).Split('\n') : TextsOf(row);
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

        popup.Equip(CinderHelm);                      // +180 maximum health, fire critical rating 24 (the file)
        popup.Show(BackpackPopup.Tab.Stats);
        var after = RunStats.For(popup.Run, Pack);
        Assert.Equal(before.MaxHealth + 180, after.MaxHealth);
        Assert.Equal((before.MaxHealth + 180).ToString(), popup.StatsSummary.Single(s => s.Label == "Max health").Text);
        Assert.Equal("0%", Row(before, "fire").CriticalText);
        Assert.Equal("24 (30%)", Shown(popup, "fire")[4]);          // level 50: 72 / (72 + 50) x 0.5 = 0.295
        Assert.Equal("0%", Shown(popup, "ice")[4]);
    });

    /// <summary>One of the player's own pieces that they took off the website is still in the bag of a saved run: the Gear tab opens all the same and counts the pieces it shows.</summary>
    [Fact]
    public void Gear_ABagPieceThePackNoLongerHas_IsLeftOut() => Sta.Run(() =>
    {
        var popup = new BackpackPopup(Iced() with { GearBag = new[] { Pack.Gear[0].Id, "custom.gear.gone" } }, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, 1280, 720);
        Assert.Contains(ArcanaDuel.Art.NewLook.On ? "In your bag (1)" : "Bag (1)", TextsOf(popup));
    });

    [Fact]
    public void Stats_ItsTabButton_ShowsTheTab_AndTheBoardHoldsTheTabsAndTheTable() => Sta.Run(() =>
    {
        var popup = new BackpackPopup(Iced(), PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, 1280, 720);
        var button = Sta.Descendants(popup).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == "BackpackTab_Stats");
        Sta.Tap(button);
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Sta.Layout(popup, 1280, 720);

        if (ArcanaDuel.Art.NewLook.On) { Sta.EverythingHasItsRoom(popup, 1280, 720, "the stats"); NoOtherGame(popup); return; }
        // Five tabs and Close, and the widest table row, lie inside the board (its 720 less the 26 of padding each side).
        var board = (FrameworkElement)popup.Children[0];
        Assert.Equal(720, board.ActualWidth, 1);
        double Right(FrameworkElement e) => e.TransformToAncestor(board).TransformBounds(new Rect(e.RenderSize)).Right;
        double inner = board.ActualWidth - 26;
        var close = Sta.Descendants(popup).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == "BackpackClose");
        Assert.True(Right(close) <= inner, $"Close ends at {Right(close):0}, the board's inside ends at {inner:0}");
        foreach (var row in Sta.Descendants(popup).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).StartsWith("StatsRow_", StringComparison.Ordinal)))
            Assert.True(Right((FrameworkElement)row.Parent) <= inner, $"{AutomationProperties.GetAutomationId(row)} ends at {Right((FrameworkElement)row.Parent):0}");

        // The tab is no place for another game's name.
        NoOtherGame(popup);
    });

    private static void NoOtherGame(BackpackPopup popup)
    {
        string all = string.Join("|", TextsOf(popup));
        Assert.Contains("Max mana", all, StringComparison.Ordinal);      // 0.8.4.4: wizards have mana
        Assert.DoesNotContain("Wizard101", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("W101", all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stats_OnTheMap_TheBackpackOpensOnTheStatsTab() => Sta.Run(() =>
    {
        var map = new RunMapPage(Iced(), PlaySpeed.Normal, Pack);
        map.OpenBackpack(BackpackPopup.Tab.Stats);
        Assert.NotNull(map.Popup);
        Assert.Equal(BackpackPopup.Tab.Stats, map.Popup!.Shown);
        Assert.Equal(DuelSetup.Schools.Count, map.Popup.StatsTable.Count);
    });

    [Fact]
    public void Stats_ARatingWithItsChance_FitsItsColumn() => Sta.Run(() =>
    {
        // The game's own pool: hat critical rating 59, boots 46, wand fire 74, robe block rating 134. Fire: 179, so 537 / 587 x 0.5 = 46%; the others 105: 315 / 365 x 0.5 = 43%.
        var pack = RunPools.Apply(Pack, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);
        var run = Runs.New(7, "fire", 2, pack) with { GearWorn = new[] { "custom.gear.fire-hat-c-l50", "custom.gear.fire-robe-c-l50", "custom.gear.fire-boots-c-l50", "custom.gear.fire-wand-c-l50" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, pack);
        Sta.Layout(popup, 1280, 720);
        Assert.Equal(("179 (46%)", "134"), (Shown(popup, "fire")[4], Shown(popup, "fire")[5]));
        Assert.Equal(("105 (43%)", "134"), (Shown(popup, "ice")[4], Shown(popup, "ice")[5]));
        // The widest there will be is a rating of four figures: it stays inside its 88.
        foreach (string words in new[] { Shown(popup, "fire")[4], "1000 (100%)" })
        {
            var text = PageParts.Text(words, 16, Palette.Paper);
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double wide = text.DesiredSize.Width;
            Assert.True(wide <= 88, $"'{words}' is {wide:0} wide");
        }
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) Shots.Save(popup, 1280, 720, System.IO.Path.Combine(folder, "backpack-stats-ratings.png"));
    });

    /// <summary>The widest of it there will be: every number, of one school, three and four figures.</summary>
    private static readonly Gear Charm = new("test.charm", "Charm")
    {
        Slot = "amulet", StunResist = 0.25, Archmastery = 112, ShadowRating = 140, PipConversionBySchool = new Dictionary<string, double> { ["balance"] = 1000 },
    };

    [Fact]
    public void Stats_TheNewerNumbers_HaveOneMoreLine_OnlyWhenThereAreAny_AndItFits() => Sta.Run(() =>
    {
        var pack = Pack with { Gear = Pack.Gear.Append(Charm).ToArray() };
        var bare = new BackpackPopup(Runs.New(7, "fire", 1, pack), PlaySpeed.Normal, BackpackPopup.Tab.Stats, pack);
        Sta.Layout(bare, 1280, 720);
        Assert.Empty(bare.StatsExtras);             // control: level 1 without gear
        Assert.DoesNotContain("Stun resist", TextsOf(bare));

        var popup = new BackpackPopup(Runs.New(7, "fire", 2, pack) with { GearWorn = new[] { Charm.Id } }, PlaySpeed.Normal, BackpackPopup.Tab.Stats, pack);
        Sta.Layout(popup, 1280, 720);
        Assert.Equal(new[] { "Stun resist 25%", "Archmastery 152", "Shadow pip rating 140", "Balance pip conversion 1000 (63%)" }, popup.StatsExtras.Select(e => $"{e.Label} {e.Text}"));
        if (ArcanaDuel.Art.NewLook.On)
        {
            var said = TextsOf(popup);
            foreach (var (label, words) in popup.StatsExtras) { Assert.Contains(label, said); Assert.Contains(words, said); }
            Sta.EverythingHasItsRoom(popup, 1280, 720, "the stats with one more line");
            return;
        }
        // Each word whole and beside the next one: a cell is a quarter of the line.
        foreach (var (label, words) in popup.StatsExtras)
            foreach (string word in new[] { label, words })
            {
                var text = Sta.Descendants(popup).OfType<TextBlock>().First(b => b.Text == word);
                double cell = ((FrameworkElement)((FrameworkElement)text.Parent).Parent).ActualWidth / 4;
                var probe = PageParts.Text(word, word == label ? 14 : 20, Palette.Paper, 0, bold: word != label);
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(probe.DesiredSize.Width <= cell, $"'{word}' is {probe.DesiredSize.Width:0} wide in {cell:0}");
            }
        // The last row of the table is still inside the board.
        var board = (FrameworkElement)popup.Children[0];
        var last = Sta.Descendants(popup).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == "StatsRow_balance");
        double bottom = last.TransformToAncestor(board).TransformBounds(new Rect(last.RenderSize)).Bottom;
        Assert.True(bottom <= board.ActualHeight, $"the table ends at {bottom:0}, the board at {board.ActualHeight:0}");
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
            Shots.Save(popup, 1280, 720, System.IO.Path.Combine(folder, "app-stats-new-line.png"));
    });

    [Fact]
    public void An_enemys_hover_says_what_it_is_weak_to() => Sta.Run(() =>
    {
        WizardChrome Chrome(params string[] weak) => new(new Seat(1, 0), "Gravel Sphinx Intern", "ice", "Ice", "#4a90c8", 310, 310, 1, "310/310", new List<PipMark>(), Array.Empty<EffectChip>(), false, false, 1, 5) { Weaknesses = weak };
        static UIElement Parchment(ToolTip tip) { var inside = (UIElement)tip.Content; tip.Content = null; return inside; }      // a tool tip cannot lie on a page
        var tip = Parchment(NameTip.For(Chrome("Takes 45% more from storm", "Takes 20% more from fire and death"), "Gravel Sphinx Intern, Ice wizard, level 5: 1 pip"));
        Assert.Contains("Takes 45% more from storm", TextsOf(tip));
        Assert.Contains("Takes 20% more from fire and death", TextsOf(tip));
        Assert.DoesNotContain(TextsOf(Parchment(NameTip.For(Chrome(), "Gravel Sphinx Intern"))), t => t.StartsWith("Takes", StringComparison.Ordinal));      // control
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        var page = new Canvas { Width = 440, Height = 200 };
        Canvas.SetLeft(tip, 20); Canvas.SetTop(tip, 20);
        page.Children.Add(tip);
        Shots.Save(page, 440, 200, System.IO.Path.Combine(folder, "app-enemy-tip-weakness.png"));
    });
}
