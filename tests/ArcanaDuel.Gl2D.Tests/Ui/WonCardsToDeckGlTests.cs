using System.Reflection;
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

/// <summary>P1 note 7 (user 2026-12-09), the Gl2D twin of the WPF <c>WonCardsToDeckScreenTests</c>: the setting "Add won cards to my deck" (ON by default) in the backpack's Settings tab, saved with the
/// settings, and honoured by the router where a won card is taken (a reward pick) and by the bazaar. The rules are Play's <c>WonCardsToDeckTests</c>. Every router has a folder of its own under the
/// temp folder; no real window is shown. Settings are saved and loaded there, so these run from Bash (their own copy of the settings folder).</summary>
[Collection("GlSounds")]
public sealed class WonCardsToDeckGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-wondeck-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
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
        host.Layout(W, H);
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

    private static string Words(Element e) => string.Join("|", Seen.Words(e));

    private AppRouter Router(string computer, bool? addWon = null, bool freshSettings = true)
    {
        string at = Path.Combine(_root, computer);
        if (freshSettings)
        {
            var s = new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name };
            (addWon is { } w ? s with { AddWonCardsToDeck = w } : s).Save(at);
        }
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).FirstOrDefault(x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        Click(router.Host, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private static RunMapPage NewRun(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        if (router.CurrentRoute == AppRouter.Route.RunStart)                                         // a saved run of this folder is taken up instead
        {
            Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("ice");
            ClickButton(router, "Start the run");
            // U21: a new run opens with its start pack; it goes where the setting says (a place picked here would be remembered).
            ClickButton(router, "Take them all");
        }
        return Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static T Private<T>(object target, string name, params object?[] args) =>
        (T)target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args)!;

    private static void SetRun(AppRouter router, Func<RogueRun, RogueRun> change)
    {
        var field = typeof(AppRouter).GetField("run", BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(router, change((RogueRun)field.GetValue(router)!));
    }

    private static Spell Fresh(RogueRun run) =>
        Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 and <= 1 && DeckRules.FamilyCopies(run.Deck!, s.Family, false) == 0);

    // ---- the Settings tab ----

    [Fact]
    public void BackpackSettings_HasTheSwitch_OnByDefault_AndEachButtonSaysWhatWasChosen()
    {
        var popup = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
        var host = Mount(popup);
        Assert.Contains("Add won cards to my deck", Words(popup));
        Assert.True(popup.AddWonToDeck);                                                              // ON by default
        Assert.True(popup.AddWonButton(true).On());
        var chosen = new List<bool>();
        popup.AddWonChosen += chosen.Add;
        popup.AddWonButton(false).Tap();
        Assert.Equal(new[] { false }, chosen);
        Frame(host);
        Assert.False(popup.AddWonToDeck);
        Assert.True(popup.AddWonButton(false).On());                                                    // the tab is drawn again with Off picked
        Assert.False(popup.AddWonButton(true).On());
        popup.AddWonButton(true).Tap();
        Assert.Equal(new[] { false, true }, chosen);
        Assert.True(popup.AddWonToDeck);

        // CONTROL: a popup made with the setting off shows it off (the buttons follow the value, they are not always "On").
        var off = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, addWonToDeck: false);
        Mount(off);
        Assert.False(off.AddWonToDeck);
        Assert.True(off.AddWonButton(false).On());
    }

    [Fact]
    public void TheSwitch_IsSavedWithTheSettings_AndTheNextRouterStartsWithIt()
    {
        var router = Router("here");
        var map = NewRun(router);
        Assert.True(Settings.Load(Path.Combine(_root, "here")).AddWonCardsToDeck);                    // CONTROL: on before the tap
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        router.Host.Layout(W, H);
        map.Popup!.AddWonButton(false).Tap();
        Assert.False(Settings.Load(Path.Combine(_root, "here")).AddWonCardsToDeck);                   // saved with the other settings at once

        var again = Router("here", freshSettings: false);                                             // a new router on the same folder reads it back
        var map2 = NewRun(again);
        map2.OpenBackpack(BackpackPopup.Tab.Settings);
        again.Host.Layout(W, H);
        Assert.False(map2.Popup!.AddWonToDeck);
    }

    // ---- the router honours it ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARewardPick_GoesToTheDeckWhenItIsOn_AndToTheCollectionOnlyWhenItIsOff(bool on)
    {
        var router = Router("here", on);
        NewRun(router);
        var card = Fresh(router.CurrentRun!);
        int before = DeckRules.Count(router.CurrentRun!.Deck!, false), had = DeckRules.Copies(router.CurrentRun!.Deck!, card.Id, false) + DeckRules.Copies(router.CurrentRun!.Deck!, card.Id, true);

        Private<object?>(router, "ShowRewards", new[] { new RewardOffer(false, new[] { card }, null) }.ToList(), 0);      // the pick the router shows after a win
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Click(router.Host, page.TakeButtons[0]);

        var run = router.CurrentRun!;
        Assert.Equal(had + 1, run.Collection[card.Id]);                                                     // owned either way
        Assert.Equal(on ? 1 : 0, DeckRules.Copies(run.Deck!, card.Id, false));                         // CONTROL: flipping the setting flips where it lands
        Assert.Equal(before + (on ? 1 : 0), DeckRules.Count(run.Deck!, false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADungeonPrize_FollowsTheSetting(bool on)
    {
        var run = Runs.New(3, "fire", 1, Pack) with { Level = 12 };
        int before = DeckRules.Count(run.Deck!, false);
        var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Dungeon, 12, Array.Empty<int>()), Pack) { AddWonCardsToDeck = on };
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
        for (int k = 0; k < gear.Count; k++) { Click(host, page.Button($"DungeonGear_{k}_{gear[k][0]}")!); Frame(host); }
        Click(host, page.Button($"DungeonPack_{page.Prize.Packs[0].Kind}")!);
        Frame(host);
        Click(host, page.Button("EventTakePrize")!);
        var after = step!.Run;
        Assert.True(after.Collection.Values.Sum() >= 1);                                              // the prize cards are owned either way
        Assert.Equal(on, DeckRules.Count(after.Deck!, false) > before);                               // CONTROL: flipping the setting flips whether any went into the deck
        if (!on) Assert.Equal(before, DeckRules.Count(after.Deck!, false));
    }

    // ---- U35 (0.8.4.3): a fight INSIDE a RunEventPage must grant its level-up picks on the post-fight run, not a stale router field ----

    [Fact]
    public void A_fight_inside_a_run_event_page_grants_picks_on_the_post_fight_run_not_a_stale_field()
    {
        // The Gl2D twin of the WPF U35 repro. A mystery RunEventPage holds its own page.Run while the router field (run) is the pre-event copy; the router wires
        // page.Finished -> AfterStep, which must adopt the fight's step.Run BEFORE ShowRewards applies the level-up picks. A stale field would build the picks and the
        // save on the pre-fight run.
        var router = Router("here");
        NewRun(router);

        int baseLevel = router.CurrentRun!.Level;
        var node = new MapNode(99, 0, 0, EventKind.Mystery, baseLevel, Array.Empty<int>());
        Private<object?>(router, "EnterNode", node);                                                  // the real router wiring: page.Finished -> AfterStep
        var page = Expect<RunEventPage>(router, AppRouter.Route.RunEvent);
        int baseColl = Runs.CardsOwned(page.Run);

        // A fight ended inside the page, built from page.Run (mirrors PlayRunFight's `() => page.Run` base), advancing three levels -> three level-up card picks.
        var afterFight = page.Run with { Level = baseLevel + 3 };
        var step = new StepResult(afterFight, RunOver: false, OffersReward: false)
        { LevelsReached = new[] { baseLevel + 1, baseLevel + 2, baseLevel + 3 } };
        typeof(RunEventPage).GetField("_fighting", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, true);   // EventFight would set this; the fight is synthesized for determinism
        page.FightEnded(step);          // mystery fight -> Finished(step) -> router.AfterStep -> run = step.Run -> ShowRewards

        int picks = 0;
        while (router.CurrentRoute == AppRouter.Route.RunReward)
        {
            var reward = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
            Click(router.Host, reward.TakeButtons[0]);
            picks++;
        }
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.Equal(3, picks);

        var run = router.CurrentRun!;
        Assert.Equal(baseLevel + 3, run.Level);                               // the field adopted the post-fight run, not the stale pre-event copy
        Assert.Equal(baseColl + 3, Runs.CardsOwned(run));             // one owned card per pick, none lost
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(baseLevel + 3, saved!.Level);                           // the save on disk is the post-fight run with every pick
        Assert.Equal(baseColl + 3, Runs.CardsOwned(saved));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABazaarBuy_FollowsTheSetting(bool on)
    {
        var router = Router("here", on);
        NewRun(router);
        SetRun(router, r => r with { Gold = 100000 });
        var node = new MapNode(40, 5, 2, EventKind.Bazaar, 1, Array.Empty<int>());
        Private<object?>(router, "EnterNode", node);
        var page = Expect<RunEventPage>(router, AppRouter.Route.RunEvent);
        var spells = Bazaar.Stock(router.CurrentRun!, node, Pack).Spells;
        int index = spells.ToList().FindIndex(o => DeckRules.WhyNotAdd(router.CurrentRun!.Deck!, o.Spell, false, RunGear.Limits(router.CurrentRun!, Pack)) is null);
        Assert.True(index >= 0);
        var spell = spells[index].Spell;
        int had = DeckRules.Copies(page.Run.Deck!, spell.Id, false);

        page.Buy(index);

        Assert.True(page.Run.Collection[spell.Id] >= 1);                                              // owned either way
        Assert.Equal(had + (on ? 1 : 0), DeckRules.Copies(page.Run.Deck!, spell.Id, false));
    }

    // ---- the place picked last ----

    [Fact]
    public void ThePlaceOfTheCards_StaysAsPicked_OnTheNextPages_AndInTheNextRouter_UntilTheSwitchIsUsed()
    {
        string at = Path.Combine(_root, "here");
        var router = Router("here");
        NewRun(router);
        RewardPickPage Offer()
        {
            var now = (RogueRun)typeof(AppRouter).GetField("run", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(router)!;
            Private<object?>(router, "ShowRewards", new[] { new RewardOffer(false, new[] { Fresh(now) }, null) }.ToList(), 0);
            router.Host.Layout(W, H);
            return Assert.IsType<RewardPickPage>(router.Current);
        }
        Assert.Equal(CardDestination.MainDeck, Offer().Destination);                                           // CONTROL: as the switch says, while nothing was picked
        ClickButton(router, "Treasure");
        Assert.Equal(CardDestination.Treasure, Offer().Destination);
        Assert.Equal(CardDestination.Treasure, Settings.Load(at).LastCardPlace);
        Assert.True(Settings.Load(at).AddWonCardsToDeck);

        Private<object?>(router, "EnterNode", new MapNode(40, 5, 2, EventKind.Campfire, 12, Array.Empty<int>()));
        router.Host.Layout(W, H);
        var room = Assert.IsType<RunEventPage>(router.Current);
        Assert.Equal((CardDestination.Treasure, CardDestination.Treasure), (room.CombineDestination, room.PrizeDestination));
        room.ChooseCombineDestination(CardDestination.Collection);
        Assert.Equal(CardDestination.Collection, Offer().Destination);

        var again = Router("here", freshSettings: false);
        var map = NewRun(again);
        Assert.Equal(CardDestination.Collection, Settings.Load(at).CardPlace);
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        again.Host.Layout(W, H);
        map.Popup!.AddWonButton(false).Tap();
        map.Popup!.AddWonButton(true).Tap();
        Assert.Null(Settings.Load(at).LastCardPlace);
        Assert.Equal(CardDestination.MainDeck, Settings.Load(at).CardPlace);
    }
}
