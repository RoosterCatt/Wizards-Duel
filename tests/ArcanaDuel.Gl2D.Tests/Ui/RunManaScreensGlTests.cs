using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>0.8.4.4, the twin of the WPF <c>RunManaScreensTests</c>: the mana of a run and of a duel on the screen. Beside the health on the plates of the own side (ours: the other side's is not shown), and in
/// every block of a run that says the health.</summary>
[Collection("GlSounds")]
public sealed class RunManaScreensGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private static MapNode At(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static void Lay(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
    }

    private static IEnumerable<T> All<T>(Element e) where T : Element
    {
        if (e is T t) yield return t;
        foreach (var c in e.VisualChildren)
            foreach (var hit in All<T>(c)) yield return hit;
    }

    private static string[] Words(Element page) => All<TextBlock>(page).Select(t => t.Text).ToArray();
    private static void Press(RunEventPage page, string id) => page.Button(id)!.OnKeyDown(new KeyEventArgs(Key.Enter));

    private static WizardBadge[] Badges(ShotStates.Shot shot, int w, int h)
    {
        var screen = DuelShots.Snapshot(shot);
        Lay(screen, w, h);
        return All<WizardBadge>(screen).ToArray();
    }

    private static RogueRun Tired(int? mana)
    {
        var run = Runs.New(3, "fire", 2, Pack);
        return run with { Gold = 5000, Mana = mana };
    }

    /// <summary>What stands where a run says how the wizard is: its mana and the most, in the block of the health. The run's own number is asked for as well, so a page that always says "full" fails.</summary>
    [Fact]
    public void Every_page_of_a_run_that_names_the_health_names_the_mana() => Quiet(() =>
    {
        var run = Tired(7);
        string now = $"Mana 7 of {RunGear.MaxMana(run, Pack)}", most = $"Mana {RunGear.MaxMana(run, Pack)} of {RunGear.MaxMana(run, Pack)}";
        foreach (var (name, make) in new (string, Func<RogueRun, Element>)[]
        {
            ("fight", r => new RunEventPage(r, At(EventKind.Dungeon), Pack)),
            ("campfire", r => new RunEventPage(r, At(EventKind.Campfire), Pack)),
            ("map", r => new RunMapPage(r, PlaySpeed.Normal, Pack)),
            ("backpack", r => new BackpackPopup(r, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack)),
            ("run over", r => new RunOverPage(r, cleared: false, floorsCleared: 0, pack: Pack)),
        })
        {
            var tired = make(run);
            var fresh = make(run with { Mana = null });
            Lay(tired);
            Lay(fresh);
            Assert.True(Words(tired).Contains(now), $"{name}: {string.Join(" | ", Words(tired))}");
            Assert.True(Words(fresh).Contains(most), $"{name}, full: {string.Join(" | ", Words(fresh))}");
            Assert.DoesNotContain(now, Words(fresh));
        }
        Assert.Equal($"Level {run.Level}, health {run.Health} of {RunGear.MaxHealth(run)}, mana 7 of {RunGear.MaxMana(run, Pack)}, 5000 gold", RunParts.Standing(run, Pack));
        var bazaar = new RunEventPage(run, At(EventKind.Bazaar), Pack);
        Lay(bazaar);
        Assert.Contains(Words(bazaar), t => t.Contains($"mana 7 of {RunGear.MaxMana(run, Pack)}", StringComparison.Ordinal));
        var stats = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, Pack);
        Assert.Contains(("Max mana", RunGear.MaxMana(run, Pack).ToString()), stats.StatsSummary);
    });

    [Fact]
    public void A_campfire_is_worth_it_when_only_mana_is_missing_and_says_so() => Quiet(() =>
    {
        var run = Tired(7);
        run = run with { Health = RunGear.MaxHealth(run) };
        var page = new RunEventPage(run, At(EventKind.Campfire), Pack);
        Lay(page);
        Assert.Contains($"Your mana is back to {RunGear.MaxMana(run, Pack)}.", Words(page));
        Assert.DoesNotContain(Words(page), t => t.StartsWith("You are not hurt", StringComparison.Ordinal));
        Assert.Contains(RunWords.RestLead(run), Words(page));
        // CONTROL: nothing is missing and it does say that.
        var well = new RunEventPage(run with { Mana = null }, At(EventKind.Campfire), Pack);
        Lay(well);
        Assert.Contains(Words(well), t => t.StartsWith("You are not hurt", StringComparison.Ordinal));
    });

    [Fact]
    public void The_mana_potion_can_be_bought_when_only_mana_is_missing_and_the_health_potion_stays() => Quiet(() =>
    {
        var run = Tired(7);
        run = run with { Health = RunGear.MaxHealth(run) };
        var page = new RunEventPage(run, At(EventKind.Bazaar, 50), Pack);
        Lay(page);
        Press(page, "BazaarManaPotion");
        Assert.Null(page.Run.Mana);
        Assert.Equal(run.Gold - Bazaar.ManaPotionPrice(run.Level), page.Run.Gold);
        Lay(page);
        Assert.Contains(RunWords.ManaPotionDrunk, Words(page));
        Assert.False(page.Button("BazaarManaPotion") is not null, "one a visit");
        Assert.True(page.Button("BazaarPotion") is not null, "the health potion is still there");
        Press(page, "BazaarReroll");
        Lay(page);
        Assert.False(page.Button("BazaarManaPotion") is not null, "a reroll brings none back");
        // CONTROL: too little gold and it is refused.
        page = new RunEventPage(run with { Gold = Bazaar.ManaPotionPrice(run.Level) - 1 }, At(EventKind.Bazaar, 50), Pack);
        Lay(page);
        Press(page, "BazaarManaPotion");
        Assert.Equal(7, page.Run.Mana);
    });

    /// <summary>[user 2026-12-22] A run that started with "Mana" off says nothing of mana, anywhere.</summary>
    [Fact]
    public void A_run_without_mana_never_speaks_of_it() => Quiet(() =>
    {
        var run = Tired(null) with { ManaOff = true };
        foreach (var (name, make) in new (string, Func<RogueRun, Element>)[]
        {
            ("fight", r => new RunEventPage(r, At(EventKind.Dungeon), Pack)),
            ("campfire", r => new RunEventPage(r, At(EventKind.Campfire), Pack)),
            ("bazaar", r => new RunEventPage(r, At(EventKind.Bazaar), Pack)),
            ("map", r => new RunMapPage(r, PlaySpeed.Normal, Pack)),
            ("backpack", r => new BackpackPopup(r, PlaySpeed.Normal, BackpackPopup.Tab.Stats, Pack)),
            ("run over", r => new RunOverPage(r, cleared: false, floorsCleared: 0, pack: Pack)),
        })
        {
            var page = make(run);
            Lay(page);
            string? said = Words(page).FirstOrDefault(t => t != WhyNot.NotEnoughMana && !t.StartsWith("Mana +", StringComparison.Ordinal) && t.Contains("mana", StringComparison.OrdinalIgnoreCase));      // the first lies hidden on every card, the second is what a piece of gear gives
            Assert.True(said is null, $"{name}: {said}");
            var with = make(run with { ManaOff = false });                     // CONTROL
            Lay(with);
            Assert.Contains(Words(with), t => t.Contains("mana", StringComparison.OrdinalIgnoreCase));
        }
        Assert.DoesNotContain("mana", RunParts.Standing(run, Pack));
        var view = RogueShots.CoopView();
        var party = RogueScreens.Party(view with { Party = view.Party.Select(m => m with { Left = false, Down = false, Mana = 0, MaxMana = 0 }).ToArray() }, 0);
        Lay(party);
        Assert.DoesNotContain(Words(party), t => t.Contains("Mana", StringComparison.Ordinal));
        Assert.Contains(Words(party), t => t.Contains("gold", StringComparison.Ordinal));
    });

    [Fact]
    public void The_party_of_a_run_with_others_shows_each_wizards_mana() => Quiet(() =>
    {
        var view = RogueShots.CoopView();
        view = view with { Party = view.Party.Select((m, i) => m with { Left = false, Down = false, Mana = 3 + i, MaxMana = 40 }).ToArray(), Mana = 3, MaxMana = 40 };
        var party = RogueScreens.Party(view, 0);
        Lay(party);
        for (int i = 0; i < view.Party.Count; i++) Assert.Contains(Words(party), t => t.Contains($"Mana {3 + i} of 40", StringComparison.Ordinal));
        var me = RogueScreens.Me(view);
        Lay(me);
        Assert.Contains("Mana 3 of 40", Words(me));
    });

    /// <summary>The blue number is on the plates of the own side and nowhere else, whole, after the health and clear of what follows: 8 a side with pets, the longest numbers included (15234 health, 290 mana).
    /// An ordinary wizard's numbers keep 90% of their size or more, the longest ones get smaller together, to 75% at the least.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1040)]
    public void The_plates_of_the_own_side_show_the_mana_beside_the_health(int w, int h) => Quiet(() =>
    {
        foreach (var shot in new[] { ShotStates.Big3v3(), ShotStates.Pets4v4(), ShotStates.Pets8v8() })
        {
            var badges = Badges(shot, w, h);
            foreach (var wizard in shot.View.Wizards)
            {
                var plate = (NamePlate)badges.Single(b => b.Seat == wizard.Seat).Plate;
                string want = wizard.Seat.Team == shot.View.Player.Seat.Team && wizard.Minion is null ? $"{wizard.Mana}/{wizard.MaxMana}" : "";      // now / most (playtest of 0.8.4.4)
                Assert.Equal(want, plate.ManaText);
                if (want.Length == 0) { Assert.Equal(default, plate.LineSpots); continue; }
                var (healthEnd, from, end, next) = plate.LineSpots;
                // Beside the health while both fit there at 90%, else on a line of its own under it (now / most is longer than the one number was).
                Assert.True((plate.ManaBelow ? from < healthEnd : healthEnd < from) && from < end && end <= next + 0.01, $"{shot.Name} {w}x{h} {wizard.Name}: {plate.LineSpots}");
                Assert.True(plate.Squeeze >= (wizard.Health > 9999 ? 0.75 : 0.9), $"{shot.Name} {w}x{h} {wizard.Name}: drawn at {plate.Squeeze:P0}");
            }
        }
        // CONTROL: a wizard without mana has no number, on the own side too.
        var none = ShotStates.Fresh1v1();
        none = none with { View = none.View with { Wizards = none.View.Wizards.Select(x => x with { Mana = null, MaxMana = 0 }).ToArray() } };
        Assert.All(Badges(none, w, h), b => Assert.Equal("", ((NamePlate)b.Plate).ManaText));
    });

    /// <summary>The wizard's plate behind its pet's (swapped): health, mana and then the pips, on the band. The health stands there without the most it can be (ours): with it the pips lay on top of each other.</summary>
    [Fact]
    public void The_band_of_a_wizard_behind_its_pet_shows_health_then_mana_then_pips() => Quiet(() =>
    {
        foreach (var (shot, side) in new[] { (ShotStates.Pets4v4(), 4), (ShotStates.Pets8v8(), 8) })
        {
            var circle = new CircleView();
            Lay(circle);
            circle.Show(shot.View, side, Array.Empty<Seat>(), shot.View.Player.Seat);
            Lay(circle);
            circle.SwapOf(new Seat(0, 0))!.Tap();
            Lay(circle);
            if (Environment.GetEnvironmentVariable("WDSHOT") is { } to) File.WriteAllBytes($"{to}/band{side}.rgba", ChromeSheet.Render(circle, 1280, 720));
            var plate = (NamePlate)circle.PlateOf(new Seat(0, 0))!.Plate;
            Assert.True(plate.Sliver);
            Assert.Equal("120/120", plate.ManaText);      // the band itself draws what is left, as for the health: there is no room for the most of both and the pips
            var (healthEnd, from, end, next) = plate.LineSpots;
            Assert.True(healthEnd < from && from < end && end < next, plate.LineSpots.ToString());
            Assert.True(plate.Squeeze >= 0.9, $"{side} a side: drawn at {plate.Squeeze:P0}");
            Assert.True(plate.PipGap >= 8, $"{side} a side: the pips are {plate.PipGap:0.0} apart");
            Assert.Equal("", ((NamePlate)circle.PlateOf(new Seat(0, -1))!.Plate).ManaText);
        }
    });
}
