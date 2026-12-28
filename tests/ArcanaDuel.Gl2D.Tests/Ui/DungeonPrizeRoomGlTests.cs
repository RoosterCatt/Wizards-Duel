using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The twin of the WPF <c>DungeonPrizeRoomTests</c> (0.8.4.4, task 4.4): the dungeon prize with the gear of the pool file has every Take button inside the smallest window, and no row
/// lies over another, alone and in co-op.</summary>
[Collection("GlSounds")]
public sealed class DungeonPrizeRoomGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    private static void Show(UiHost host, string? name = null)
    {
        var pixels = Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });
        if (name is not null && Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"gl-{name}.png"), pixels, W, H);
    }

    private static RogueRun Wizard(string school, int level, int seed) => Runs.New(seed, school, 2, Pack) with { Level = level };
    private static MapNode Node(int level) => new(40, 5, 2, EventKind.Dungeon, level, Array.Empty<int>());
    private static IEnumerable<Element> All(Element e) => e.VisualChildren.SelectMany(All).Prepend(e);

    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(180)]
    public void Alone_every_Take_button_is_inside_the_board_and_the_cards_leave_their_heading_free(int level)
    {
        var wrong = new List<string>();
        foreach (string school in new[] { "fire", "balance" })
            for (int seed = 1; seed <= 8; seed++)
            {
                var run = Wizard(school, level, seed);
                var page = new RunEventPage(run, Node(level), Pack);
                var host = new UiHost(Fonts) { Root = page };
                for (int fight = 0; fight < 3; fight++)
                {
                    Show(host);
                    page.Button("EventFight")!.OnKeyDown(new KeyEventArgs(Key.Enter));
                    page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
                }
                void Check(string state)
                {
                    Show(host, seed == 1 && school == "fire" && state != "pack" ? $"dungeon-solo{(state == "new" ? "" : "-taken")}-l{level}" : null);
                    if (Seen.New)
                    {
                        Assert.Equal(6, page.ButtonIds.Count(i => i.StartsWith("DungeonGear_", StringComparison.Ordinal)));
                        Seen.EverythingHasItsRoom(page, W, H, $"{school} {seed} {state}");
                        double Of(IEnumerable<Element> parts, Func<Rect, double> side, bool low) => low ? parts.Select(p => side(HoverTip.OnScreen(p))).DefaultIfEmpty(0).Max() : parts.Select(p => side(HoverTip.OnScreen(p))).DefaultIfEmpty(H).Min();       // no cards before a pack is chosen
                        double kinds = Of(Seen.Ids(page, "DungeonPack_").Select(i => Seen.The(page, i)), r => r.Bottom, true), left = Of(Seen.Ids(page, "DungeonPack_").Select(i => Seen.The(page, i)), r => r.Left, false),
                            first = Of(All(page).OfType<CardControl>().Where(c => HoverTip.OnScreen(c).Left >= left), r => r.Top, false),
                            last = Of(All(page).OfType<CardControl>(), r => r.Bottom, true), gear = Of(page.GearTiles.Values, r => r.Top, false);
                        Assert.Equal(6, page.GearTiles.Count);
                        if (state != "new" && kinds > first + 1 || last > gear + 1) wrong.Add($"{school} {seed} {state}: packs to {kinds:0}, cards {first:0} to {last:0}, gear from {gear:0}");
                        return;
                    }
                    var board = HoverTip.OnScreen(All(page).OfType<StickerBorder>().First(b => b.Width == 1480));
                    double inside = board.Bottom - 22 * board.Height / 780;
                    var take = page.ButtonIds.Where(i => i.StartsWith("DungeonGear_", StringComparison.Ordinal)).Select(i => HoverTip.OnScreen(page.Button(i)!)).ToArray();
                    Assert.Equal(6, take.Length);
                    if (take.Max(b => b.Bottom) > inside || take.Max(b => b.Right) > board.Right) wrong.Add($"{school} {seed} {state}: {take.Max(b => b.Bottom):0} of {inside:0}");
                    // Heading, cards, gear: each under the one before it.
                    var caption = HoverTip.OnScreen(All(page).OfType<TextBlock>().First(t => t.Text.StartsWith("Spells you take", StringComparison.Ordinal)));
                    var where = HoverTip.OnScreen(page.Button("DungeonDest_MainDeck")!);
                    double heading = Math.Max(caption.Bottom, where.Bottom);
                    if (caption.Height < 12 || where.Height < 12) wrong.Add($"{school} {seed} {state}: the heading is {caption.Height:0} high, the choice beside it {where.Height:0}");
                    double head = HoverTip.OnScreen(page.Button("DungeonPack_fire")!).Bottom, cards = HoverTip.OnScreen(All(page).OfType<CardControl>().First()).Top;
                    double tiles = page.GearTiles.Values.Min(t => HoverTip.OnScreen(t).Top), low = HoverTip.OnScreen(All(page).OfType<CardControl>().First()).Bottom;
                    if (head > heading || heading > cards + 1 || low > tiles + 1) wrong.Add($"{school} {seed} {state}: packs to {head:0}, heading to {heading:0}, cards {cards:0} to {low:0}, gear from {tiles:0}");
                }
                Check("new");
                page.ChoosePack("ice");
                Check("pack");
                page.ChoosePrizeDestination(CardDestination.MainDeck);      // some cards do not go in the deck: one more line
                for (int k = 0; k < 2; k++) page.TakeDungeonGear(k, page.Prize!.GearPicks[k][1]);
                Check("taken");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count}: {string.Join("\n", wrong)}");
    }

    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(180)]
    public void In_co_op_every_Take_button_is_in_view(int level)
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var wrong = new List<string>();
        foreach (string school in new[] { "fire", "balance" })
            for (int seed = 1; seed <= 8; seed++)
            {
                var me = Wizard(school, level, seed);
                var view = RogueShots.CoopView() with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Dungeon, DungeonPrize = RunEvents.DungeonRewards(me, Node(level), Pack) };
                var page = RogueScreens.CoopNode(view, 0, lobby, Pack);
                Show(new UiHost(Fonts) { Root = page }, seed == 1 && school == "fire" ? $"dungeon-coop-l{level}" : null);
                // "Take the prize" stands where Move on comes later: nobody is told to press a button that is not there.
                Assert.Contains("TakePrize", page.Buttons.Keys);
                Assert.DoesNotContain(Seen.Words(page), t => t.Contains("press Move on", StringComparison.Ordinal));
                if (Seen.New) Seen.EverythingHasItsRoom(page, W, H, $"{school} {seed}");
                var take = page.Buttons.Where(b => b.Key.StartsWith(Seen.New ? "TakeGear_" : "Gear_", StringComparison.Ordinal)).Select(b => HoverTip.OnScreen(b.Value)).ToArray();
                Assert.Equal(6, take.Length);
                double end = Seen.New ? H : HoverTip.OnScreen(All(page).OfType<ScrollViewer>().Last()).Bottom;
                if (take.Max(b => b.Bottom) > end) wrong.Add($"{school} {seed}: {take.Max(b => b.Bottom):0} of {end:0}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count}: {string.Join("\n", wrong)}");
    }
}
