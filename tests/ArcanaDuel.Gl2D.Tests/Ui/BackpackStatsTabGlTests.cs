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
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only: max health 180, fire critical 24%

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

    private static string[] Texts(Element e) => All<TextBlock>(e).Select(t => t.Text).ToArray();

    /// <summary>The seven-cell rows of the table as drawn: the header first, then a row for each school.</summary>
    private static List<Border> TableRows(Element popup) => All<Border>(popup).Where(b => b.Child is Grid g && g.VisualChildren.Count == BackpackPopup.StatsColumns.Count).ToList();

    private static string Pct(double fraction) => BackpackPopup.Percent(fraction);

    private static RunSchoolStat Row(RunStats stats, string school) => stats.Schools.Single(r => r.School == school);

    private static IReadOnlyList<string> Cells(RunSchoolStat s) => new[] { Palette.SchoolName(s.School), Pct(s.Damage), Pct(s.Resist), Pct(s.Accuracy), Pct(s.Critical), Pct(s.Block), Pct(s.Pierce) };

    private static IReadOnlyList<string> Shown(BackpackPopup popup, string school) => popup.StatsTable.Single(r => r[0] == Palette.SchoolName(school));

    [Fact]
    public void Stats_Tab_Exists_RendersAndShowsEveryNumberOfRunStats()
    {
        var run = Iced(FrostHelm);
        var (popup, _) = Open(run);
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Assert.Equal(new[] { BackpackPopup.Tab.Gear, BackpackPopup.Tab.Stats, BackpackPopup.Tab.Deck, BackpackPopup.Tab.Settings, BackpackPopup.Tab.Save }, popup.Tabs.Select(t => t.Tab));

        var stats = RunStats.For(run, Pack);
        Assert.Equal(new[] { ("Level", stats.Level.ToString()), ("Max health", stats.MaxHealth.ToString()), ("Power pip chance", Pct(stats.PowerPipChance)), ("Starting pips", stats.StartingPips.ToString()) }, popup.StatsSummary);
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

        popup.Equip(CinderHelm);                      // +180 maximum health, +24% fire critical (the file)
        popup.Show(BackpackPopup.Tab.Stats);
        var after = RunStats.For(popup.Run, Pack);
        Assert.Equal(before.MaxHealth + 180, after.MaxHealth);
        Assert.Equal((before.MaxHealth + 180).ToString(), popup.StatsSummary.Single(s => s.Label == "Max health").Text);
        Assert.Equal(Pct(Row(before, "fire").Critical + 0.24), Shown(popup, "fire")[4]);
        Assert.Equal(Pct(Row(before, "ice").Critical), Shown(popup, "ice")[4]);
    }

    [Fact]
    public void Stats_ItsTabBoard_ShowsTheTab_AndTheBoardHoldsTheTabsAndTheTable()
    {
        var (popup, host) = Open(Iced(), BackpackPopup.Tab.Gear);
        var stats = popup.Tabs.Single(t => t.Tab == BackpackPopup.Tab.Stats).Pick;
        Click(host, stats);                           // a real click on the Stats board
        Assert.Equal(BackpackPopup.Tab.Stats, popup.Shown);
        Frame(host);

        // Five tabs and Close, and the widest table row, lie inside the board (its 720 less the 26 of padding each side).
        var board = (Element)popup.Child!;
        var b = HoverTip.OnScreen(board);
        Assert.Equal(720, b.Width, 1);
        double inner = b.Right - 26;
        var close = HoverTip.OnScreen(popup.CloseButton);
        Assert.True(close.Right <= inner, $"Close ends at {close.Right:0}, the board's inside ends at {inner:0}");
        foreach (var row in TableRows(popup))
            Assert.True(HoverTip.OnScreen(row).Right <= inner, $"a table row ends at {HoverTip.OnScreen(row).Right:0}, the board's inside ends at {inner:0}");

        // The tab is no place for mana or for another game's name.
        string all = string.Join("|", Texts(popup));
        Assert.DoesNotContain("mana", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Wizard101", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("W101", all, StringComparison.OrdinalIgnoreCase);
    }
}
