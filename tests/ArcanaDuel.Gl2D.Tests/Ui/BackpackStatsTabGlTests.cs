using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[U34] The Gl2D twin of the WPF <c>BackpackStatsTabTests</c>: the backpack's Stats tab in the OpenGL toolkit shows <see cref="RunStats.For"/> and nothing else, with the same four lead numbers,
/// the same six columns and the same seven school rows in the same order. Every number a test expects is read off that API; the one hand-worked number is the bonus of a named piece
/// (<c>gear.grand-frost-helm</c>: ice only, +0.09 ice damage, the file). The real popup is mounted on a host drawn off screen and the tab is picked with a real click on its board.</summary>
[Collection("GlSounds")]
public sealed class BackpackStatsTabGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The seven schools in the order of the table (the duel's main schools, pinned by hand: the duel's own list is not visible here).</summary>
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    private const string FrostHelm = "gear.grand-frost-helm";           // hat, ice only: +9% ice damage (the file)
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only: max health 180, fire critical rating 24

    /// <summary>An ice wizard on floor 2: level 50, wearing the plain universal set, with these pieces in the bag.</summary>
    private static RogueRun Iced(params string[] bag) => Runs.New(7, "ice", 2, Pack) with { GearBag = bag };

    private static (BackpackPopup Popup, UiHost Host) Open(RogueRun run, BackpackPopup.Tab tab = BackpackPopup.Tab.Stats)
    {
        var popup = new BackpackPopup(run, PlaySpeed.Normal, tab, Pack);
        var host = new UiHost(Fonts) { Root = popup };
        Frame(host);
        return (popup, host);
    }

    private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    private static string[] Texts(Element e) => Seen.Words(e).ToArray();

    /// <summary>The seven-cell rows of the table as drawn: the header first, then a row for each school.</summary>
    private static List<Border> TableRows(Element popup) => All<Border>(popup).Where(b => b.Child is Grid g && g.VisualChildren.Count == BackpackPopup.StatsColumns.Count).ToList();

    private static string Pct(double fraction) => BackpackPopup.Percent(fraction);

    private static RunSchoolStat Row(RunStats stats, string school) => stats.Schools.Single(r => r.School == school);

    private static IReadOnlyList<string> Cells(RunSchoolStat s) => new[] { Palette.SchoolName(s.School), Pct(s.Damage), Pct(s.Resist), Pct(s.Accuracy), s.CriticalText, s.BlockText, Pct(s.Pierce) };

    private static IReadOnlyList<string> Shown(BackpackPopup popup, string school) => popup.StatsTable.Single(r => r[0] == Palette.SchoolName(school));

    [Fact]
    public void Stats_Tab_Exists_RendersAndShowsEveryNumberOfRunStats()
    {
        var run = Iced(FrostHelm);
        var (popup, _) = Open(run);
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Assert.Equal(new[] { BackpackPopup.Tab.Gear, BackpackPopup.Tab.Stats, BackpackPopup.Tab.Deck, BackpackPopup.Tab.Settings, BackpackPopup.Tab.Save }, popup.Tabs.Select(t => t.Tab));

        var stats = RunStats.For(run, Pack);
        Assert.Equal(new[] { ("Level", stats.Level.ToString()), ("Max health", stats.MaxHealth.ToString()), ("Max mana", stats.MaxMana.ToString()), ("Power pip chance", Pct(stats.PowerPipChance)), ("Starting pips", stats.StartingPips.ToString()) }, popup.StatsSummary);
        Assert.Equal(new[] { "School", "Damage", "Resist", "Accuracy", "Critical", "Block", "Pierce" }, BackpackPopup.StatsColumns);
        Assert.Equal(Schools.Length, popup.StatsTable.Count);
        for (int i = 0; i < Schools.Length; i++)
        {
            Assert.Equal(Schools[i], stats.Schools[i].School);
            Assert.Equal(Cells(stats.Schools[i]), popup.StatsTable[i]);
        }

        // ... and it is DRAWN: the lead words and each row are in text blocks of the page, the header then the seven schools in order.
        var texts = Texts(popup);
        foreach (var (label, text) in popup.StatsSummary) { Assert.Contains(label, texts); Assert.Contains(text, texts); }
        if (Seen.New)          // the names of the columns stand over the table, a row is a place of the page
        {
            foreach (string column in BackpackPopup.StatsColumns.Skip(1)) Assert.Contains(column, texts);
            foreach (var s in stats.Schools) Assert.Equal(Cells(s), Seen.Said(Seen.The(popup, $"StatsRow_{s.School}")).Split('\n'));
            Assert.True(stats.MaxHealth > 0 && stats.Level == 50, $"level {stats.Level}, health {stats.MaxHealth}");
            return;
        }
        var rows = TableRows(popup);
        Assert.Equal(1 + Schools.Length, rows.Count);
        Assert.Equal(BackpackPopup.StatsColumns, Texts(rows[0]));
        for (int i = 0; i < stats.Schools.Count; i++) Assert.Equal(Cells(stats.Schools[i]), Texts(rows[i + 1]));
        Assert.True(stats.MaxHealth > 0 && stats.Level == 50, $"level {stats.Level}, health {stats.MaxHealth}");
    }

    [Fact]
    public void Stats_ASchoolPiece_RaisesItsSchoolsDamageOnly_AndTheOthersStay()
    {
        var bare = RunStats.For(Iced(), Pack);
        var (popup, _) = Open(Iced(FrostHelm));
        popup.Equip(FrostHelm);                       // the hat is swapped for the ice piece, through the Gear tab's own path
        popup.Show(BackpackPopup.Tab.Stats);

        Assert.Equal(Pct(Row(bare, "ice").Damage + 0.09), Shown(popup, "ice")[1]);
        Assert.NotEqual(Pct(Row(bare, "ice").Damage), Shown(popup, "ice")[1]);
        foreach (string other in Schools.Where(s => s != "ice"))
            Assert.Equal(Pct(Row(bare, other).Damage), Shown(popup, other)[1]);
        Assert.Equal(Cells(Row(RunStats.For(popup.Run, Pack), "ice")), Shown(popup, "ice"));
    }

    [Fact]
    public void Stats_ReadsTheRunAsItIsNow_AfterAPieceIsPutOn()
    {
        var run = Runs.New(7, "fire", 2, Pack) with { GearBag = new[] { CinderHelm } };
        var (popup, _) = Open(run);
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
    }

    /// <summary>One of the player's own pieces that they took off the website is still in the bag of a saved run: the Gear tab opens all the same and counts the pieces it shows.</summary>
    [Fact]
    public void Gear_ABagPieceThePackNoLongerHas_IsLeftOut()
    {
        var (popup, _) = Open(Iced() with { GearBag = new[] { Pack.Gear[0].Id, "custom.gear.gone" } }, BackpackPopup.Tab.Gear);
        Assert.Contains(Seen.New ? "In your bag (1)" : "Bag (1)", Texts(popup));
    }

    [Fact]
    public void Stats_ItsTabBoard_ShowsTheTab_AndTheBoardHoldsTheTabsAndTheTable()
    {
        var (popup, host) = Open(Iced(), BackpackPopup.Tab.Gear);
        var stats = popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Stats).Pick;
        Click(host, stats);                           // a real click on the Stats board
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Frame(host);

        if (Seen.New) { Seen.EverythingHasItsRoom(popup, W, H, "the stats"); NoOtherGame(popup); return; }
        // Five tabs and Close, and the widest table row, lie inside the board (its 720 less the 26 of padding each side).
        var board = (Element)popup.Child!;
        var b = HoverTip.OnScreen(board);
        Assert.Equal(720, b.Width, 1);
        double inner = b.Right - 26;
        var close = HoverTip.OnScreen(popup.CloseButton);
        Assert.True(close.Right <= inner, $"Close ends at {close.Right:0}, the board's inside ends at {inner:0}");
        foreach (var row in TableRows(popup))
            Assert.True(HoverTip.OnScreen(row).Right <= inner, $"a table row ends at {HoverTip.OnScreen(row).Right:0}, the board's inside ends at {inner:0}");

        NoOtherGame(popup);
    }

    /// <summary>The tab is no place for another game's name.</summary>
    private static void NoOtherGame(BackpackPopup popup)
    {
        string all = string.Join("|", Texts(popup));
        Assert.Contains("Max mana", all, StringComparison.Ordinal);      // 0.8.4.4: wizards have mana
        Assert.DoesNotContain("Wizard101", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("W101", all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stats_ARatingWithItsChance_FitsItsColumn()
    {
        // The game's own pool: hat critical rating 59, boots 46, wand fire 74, robe block rating 134. Fire: 179, so 537 / 587 x 0.5 = 46%; the others 105: 315 / 365 x 0.5 = 43%.
        var pack = RunPools.Apply(Pack, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);
        var run = Runs.New(7, "fire", 2, pack) with { GearWorn = new[] { "custom.gear.fire-hat-c-l50", "custom.gear.fire-robe-c-l50", "custom.gear.fire-boots-c-l50", "custom.gear.fire-wand-c-l50" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, pack);
        var host = new UiHost(Fonts) { Root = popup };
        Frame(host);
        Assert.Equal(("179 (46%)", "134"), (Shown(popup, "fire")[4], Shown(popup, "fire")[5]));
        Assert.Equal(("105 (43%)", "134"), (Shown(popup, "ice")[4], Shown(popup, "ice")[5]));
        // The widest there will be is a rating of four figures: it stays inside its 104.
        foreach (string words in new[] { Shown(popup, "fire")[4], "1000 (100%)" })
        {
            var text = PageParts.Text(words, 16, Palette.Paper);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var probe = new UiHost(Fonts) { Root = text };
            Frame(probe);
            double wide = HoverTip.OnScreen(text).Width;
            Assert.True(wide <= 104, $"'{words}' is {wide:0} wide");
        }
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, "gl-backpack-stats-ratings.png"), Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); }), W, H);
    }

    /// <summary>The widest of it there will be: every number, of one school, three and four figures.</summary>
    private static readonly Gear Charm = new("test.charm", "Charm")
    {
        Slot = "amulet", StunResist = 0.25, Archmastery = 112, ShadowRating = 140, PipConversionBySchool = new Dictionary<string, double> { ["balance"] = 1000 },
    };

    [Fact]
    public void Stats_TheNewerNumbers_HaveOneMoreLine_OnlyWhenThereAreAny_AndItFits()
    {
        var pack = Pack with { Gear = Pack.Gear.Append(Charm).ToArray() };
        (BackpackPopup Popup, UiHost Host) On(RogueRun run)
        {
            var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, pack);
            var host = new UiHost(Fonts) { Root = popup };
            Frame(host);
            return (popup, host);
        }
        var bare = On(Runs.New(7, "fire", 1, pack)).Popup;
        Assert.Empty(bare.StatsExtras);             // control: level 1 without gear
        Assert.DoesNotContain("Stun resist", Texts(bare));

        var (worn, host) = On(Runs.New(7, "fire", 2, pack) with { GearWorn = new[] { Charm.Id } });
        Assert.Equal(new[] { "Stun resist 25%", "Archmastery 152", "Shadow pip rating 140", "Balance pip conversion 1000 (63%)" }, worn.StatsExtras.Select(e => $"{e.Label} {e.Text}"));
        if (Seen.New)
        {
            foreach (var (label, words) in worn.StatsExtras) { Assert.Contains(label, Texts(worn)); Assert.Contains(words, Texts(worn)); }
            Seen.EverythingHasItsRoom(worn, W, H, "the stats with one more line");
            return;
        }
        // Each word whole and beside the next one: a cell is a quarter of the line.
        double cell = HoverTip.OnScreen(TableRows(worn)[0]).Width / 4;
        foreach (var (label, words) in worn.StatsExtras)
            foreach (string word in new[] { label, words })
            {
                Assert.Contains(word, Texts(worn));
                var text = PageParts.Text(word, word == label ? 14 : 20, Palette.Paper, 0, bold: word != label);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                Frame(new UiHost(Fonts) { Root = text });
                Assert.True(HoverTip.OnScreen(text).Width <= cell, $"'{word}' is {HoverTip.OnScreen(text).Width:0} wide in {cell:0}");
            }
        // The last row of the table is still inside the board.
        double bottom = HoverTip.OnScreen(TableRows(worn)[^1]).Bottom, end = HoverTip.OnScreen((Element)worn.Child!).Bottom;
        Assert.True(bottom <= end && end <= H, $"the table ends at {bottom:0}, the board at {end:0}");
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, "gl-stats-new-line.png"), Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); }), W, H);
    }
}
