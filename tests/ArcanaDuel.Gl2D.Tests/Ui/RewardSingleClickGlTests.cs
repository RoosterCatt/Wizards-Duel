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

/// <summary>P1 note 1 (user 2026-12-09), the Gl2D twin of the WPF <c>RewardSingleClickTests</c>: taking a reward is ONE click and no question. No <c>Sketch.Ask</c> is in the Gl2D
/// <c>RewardPickPage</c> or <c>RunEventPage</c> (nothing to remove); these tests guard it. Every question is recorded through <see cref="Sketch.Answer"/>, so a confirm that comes back shows up
/// in <c>asked</c>, and a control shows the recorder does hear one. The duel's held-pick Confirm and take-back (note 4) are a different thing.</summary>
[Collection("GlSounds")]
public sealed class RewardSingleClickGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(List<string> asked, Action body)
    {
        Sketch.Answer = text => { asked.Add(text); return true; };
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host);
        return host;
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

    private static Spell[] Cards(int n) => Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 5).Take(n).ToArray();

    [Fact]
    public void The_recorder_hears_a_question_when_one_is_asked_CONTROL()
    {
        var asked = new List<string>();
        Quiet(asked, () => Sketch.Ask(new Grid(), "Take it", "Take this card?", "Take", "Keep looking"));
        Assert.Equal(new[] { "Take this card?" }, asked);
    }

    [Theory]
    [InlineData(null)]       // the pick after a win
    [InlineData(7)]          // the pick for a level reached
    public void A_card_pick_takes_the_card_on_one_click_and_asks_nothing(int? forLevel)
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var cards = Cards(3);
            var page = new RewardPickPage(new RewardOffer(false, cards, forLevel), 5);
            var host = Mount(page);
            var taken = new List<IReadOnlyList<Spell>>();
            page.Taken += taken.Add;
            Click(host, page.TakeButtons[2]);                                                          // ONE click
            Assert.Equal(new[] { cards[2].Id }, Assert.Single(taken).Select(s => s.Id));
            Assert.Empty(asked);
        });
    }

    [Fact]
    public void A_pack_and_an_empty_offer_go_on_with_one_click_and_ask_nothing()
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var pack = new RewardPickPage(new RewardOffer(true, Cards(5), null), 5);
            var packHost = Mount(pack);
            var taken = new List<IReadOnlyList<Spell>>();
            pack.Taken += taken.Add;
            Click(packHost, pack.ContinueButton!);
            Assert.Equal(5, Assert.Single(taken).Count);

            var none = new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), 5);
            var noneHost = Mount(none);
            none.Taken += taken.Add;
            Click(noneHost, none.ContinueButton!);
            Assert.Equal(2, taken.Count);
            Assert.Empty(asked);
        });
    }

    [Fact]
    public void The_dungeon_prize_gear_and_prize_are_taken_with_single_clicks_and_ask_nothing()
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var run = Runs.New(3, "fire", 1) with { Level = 12 };
            var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Dungeon, 12, Array.Empty<int>()), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
            var host = Mount(page);
            page.FightWanted += (_, _) => { };
            StepResult? step = null;
            page.Finished += s => step = s;
            for (int fight = 0; fight < 3; fight++)
            {
                Frame(host);
                Click(host, page.Button("EventFight")!);
                page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
            }
            Frame(host);
            var gear = page.Prize!.GearPicks;
            for (int k = 0; k < gear.Count; k++)
            {
                Click(host, page.Button($"DungeonGear_{k}_{gear[k][0]}")!);                            // one click a piece
                Frame(host);
            }
            Click(host, page.Button($"DungeonPack_{page.Prize.Packs[0].Kind}")!);                      // one click picks the kind of pack
            Frame(host);
            Assert.Null(step);                                                                         // nothing is final before the prize button
            Click(host, page.Button("EventTakePrize")!);                                               // one click takes it all
            Assert.NotNull(step);
            Assert.Equal(gear.Select(l => l[0]), step!.Run.GearBag.Take(gear.Count));
            Assert.Empty(asked);
        });
    }
}
