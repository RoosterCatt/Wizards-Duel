using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The 226 cards of version 0.6, the 83 of 0.7.4, the 128 of 0.7.5, the 27 of 0.7.6, the 56 of 0.7.7, the 36 of 0.7.8, the 18 of 0.7.9 and the 101 of 0.7.10. <c>Cards226.txt</c>, <c>Cards83.txt</c> and so on hold their numbers as they were taken from the spell list
/// (<c>docs/spells</c>, read off the user's screenshots), written by a script that never saw the pack: a number that goes wrong in the
/// pack, the loader or the mapping shows up here. (The 101 were written by hand; <c>tools/spell-batch/check-0.7.10.py</c> compares them with the list.) What differs from the list on purpose is in <c>docs/card-sources.md</c>.
/// </summary>
public class Cards226Tests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Pack = SampleContent.StarterPackNoLanes;

    /// <summary>The cards without their other versions (<see cref="VersionTests"/>).</summary>
    private static readonly Spell[] Cards = Pack.Spells.Where(s => s.VersionOf is null && !s.ItemOnly).ToArray();       // C7: an item card has the name of the card it is another number set of

    private static readonly string[] Table = ReadTable("Cards226.txt").Concat(ReadTable("Cards83.txt")).Concat(ReadTable("Cards128.txt")).Concat(ReadTable("Cards27.txt")).Concat(ReadTable("Cards56.txt")).Concat(ReadTable("Cards36.txt")).Concat(ReadTable("Cards18.txt")).Concat(ReadTable("Cards101.txt")).ToArray();

    internal static string[] ReadTable(string name)
    {
        using var stream = typeof(Cards226Tests).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToArray();
    }

    private static string P(double percent) => Math.Round(Math.Abs(percent) * 100).ToString("0");
    private static string Signed(double percent) => (percent < 0 ? "-" : "+") + P(percent);
    private static string Schools(IReadOnlyList<string>? schools) => $"[{string.Join(",", schools ?? [])}]";
    private static string Balance(double? percent) => percent is { } p ? $"/{P(p)}[balance]" : "";
    private static string At(string? school) => school is null ? "" : "@" + school;

    private static string Show(IReadOnlyList<Modifier> modifiers) =>
        "(" + string.Join(" ", modifiers.Select(m => $"{m.Stat.ToString().ToLowerInvariant()}{Signed(m.Percent)}[{m.School}{(m.To is null ? "" : "->" + m.To)}]{(m.Incoming ? "in" : "")}")) + ")";

    private static string Show(SpellEffect e) => e switch
    {
        DamageEffect { Or.Count: > 0 } d => string.Join("|or|", d.Or.Prepend(d with { Or = [] }).Select(Show)),
        DamageEffect d => (d.IsRange ? $"d{d.Min}-{d.Max}" : $"d{d.Min}") + (d.DrainPercent > 0 ? FormattableString.Invariant($"~{d.DrainPercent:0.##}") : "") + At(d.School) + (d.PerTargetPip ? "perTargetPip" : "") + (d.Backfires > 0 ? $"backfires{P(d.Backfires)}" : ""),
        DotEffect o => $"o{o.Total}/{o.Ticks}" + (o.AtEnd ? "end" : "") + At(o.School),
        HealEffect h => $"h{h.Amount}",
        HotEffect r => $"r{r.Total}/{r.Ticks}",
        BladeEffect b => "b" + P(b.Percent) + Schools(b.Schools),
        WeaknessEffect w => "w" + P(w.Percent) + Schools(w.Schools) + Balance(w.OnBalance),
        ShieldEffect s => "s" + P(s.Percent) + Schools(s.Schools) + Balance(s.OnBalance),
        TrapEffect t => "t" + P(t.Percent) + Schools(t.Schools) + (t.OverTimeOnly ? "ot" : ""),
        CharmEffect c => c.Stat.ToString().ToLowerInvariant() + Signed(c.Percent) + Schools(c.Schools),
        AuraEffect a => (a.IsForm ? "form" : "aura") + a.Rounds + (a.PipFromRank > 0 ? $"(pip from {a.PipFromRank}{(a.PowerFromRank ? " power" : "")})" : Show(a.Modifiers)),
        GlobalEffect g => $"global{Show(g.Modifiers)}",
        StunEffect s => "stun" + (s.Rounds > 1 ? s.Rounds : ""),
        StunBlockEffect s => $"stunblock{s.Count}",
        DispelEffect x => $"dispel-{x.Kind}{(x.Reach == DispelReach.Newest ? "" : "-" + x.Reach)}".ToLowerInvariant(),
        PrismEffect p => $"prism{(p.IsCharm ? "-charm" : "")}({p.From}->{p.To})",
        AbsorbEffect a => $"absorb{a.Amount}",
        CounterEffect c => $"counter({c.School})",
        ActivateEffect d => $"activate{d.Count}x{P(d.Percent)}",
        SwapEffect x => $"swap{x.Count}-{x.What}".ToLowerInvariant(),
        DetonateEffect d => $"detonate{d.Count}x{P(d.Percent)}",
        StealEffect s => $"steal{s.Count}-{s.What}".ToLowerInvariant() + (s.Longer > 0 ? $"+{s.Longer}" : ""),
        PushEffect p => $"push{p.Count}-{p.What}".ToLowerInvariant() + At(p.School),
        CleanseEffect c => $"cleanse{c.Count}-{c.What}".ToLowerInvariant(),
        ShortenEffect s => $"shorten{s.Rounds}",
        PipsEffect p => $"pips{p.Count}" + (p.Power ? "power" : p.Shadow ? "shadow" : At(p.School)),
        PactEffect p => $"pact({char.ToLowerInvariant(p.What.ToString()[0])}{p.What.ToString()[1..]}{(p.OnCaster ? "@me" : "")} {P(p.Percent)})",
        ThreatEffect t => (t.Rounds > 0 ? "taunt" : "pacify") + Math.Abs(t.Rounds),
        BeguileEffect => "beguile",
        ConfuseEffect c => "confuse" + P(c.Chance),
        GuardianEffect g => "guardian" + P(g.Percent),
        AbsorbToBladeEffect a => $"absorbtoblade{P(a.Share)}[{a.School}]",
        ShapeEffect s => $"{s.Kind.Id} for {s.Rounds}",
        TradeEffect t => $"trade{t.Times}({string.Join("&", t.Needs.Select(Show))}=>{string.Join(" ", t.Then.Select(Show))})" + (t.ToCaster ? "me" : "") + (t.SplitsAt > 0 ? $"as one, two from {t.SplitsAt}" : ""),
        OneOfEffect o => $"oneof({string.Join(";", o.Of.Select(Show))})",
        HealWardEffect h => "healward" + Signed(h.Percent),
        LengthenEffect l => $"lengthen{l.Count}-{(l.Heal ? "heal" : "damage")}+{l.Rounds}",
        OpenBladesEffect b => $"openblades{b.Count}",
        SummonEffect s => $"summon({string.Join(" ", s.Kinds.Select(k => k.SchoolId + k.Rank))}){(s.Upgrades ? "upgrade" : "")}",
        SacrificeEffect => "sacrifice",
        RestartMinionEffect => "restart",
        BorrowEffect b => $"borrow{b.Turns}",
        SwapAllEffect => "swapall",
        SpikeEffect k => "spike" + P(k.Percent) + Schools(k.Schools),
        LoseHealthEffect l => "losehealth" + P(l.Percent),
        EnchantEffect n => "enchant: " + string.Join(", ", new[]
        {
            n.Damage > 0 ? $"+{n.Damage} damage" : "", n.Healing > 0 ? $"+{n.Healing} healing" : "", n.Accuracy > 0 ? $"+{P(n.Accuracy)}% accuracy" : "", n.Pierce > 0 ? $"+{P(n.Pierce)}% armorPierce" : "",
            n.Blade > 0 ? $"+{P(n.Blade)}% blade" : "", n.Trap > 0 ? $"+{P(n.Trap)}% trap" : "", n.Protects != Protection.None ? $"protect {n.Protects}".ToLowerInvariant() : "", n.Cloaks ? "cloak" : "",
            n.Delay != Delay.None ? $"{(n.Delay == Delay.Before ? "firstCast" : "secondCast")} +{n.MorePips}" : "", n.Into is { } into ? $"{n.From} -> ({Show(into)})" : "",
        }.Where(t => t.Length > 0)),
        _ => throw new InvalidOperationException(e.GetType().Name),
    };

    private static string Show(Need n) => $"{n.Count}{(n.AtMost ? "-" : "")} {char.ToLowerInvariant(n.What.ToString()[0])}{n.What.ToString()[1..]}{(n.OnCaster ? "@me" : n.OnEither ? "@either" : "")}"
        + n.Taking switch { Taking.Nothing => "?", Taking.All => "!", _ => "" };

    private static string Mode(TargetMode mode) => char.ToLowerInvariant(mode.ToString()[0]) + mode.ToString()[1..];

    private static string Show(Spell s) => string.Join(" / ",
        s.Id, s.Name, (s.IsX ? "X" : s.PipCost.ToString()) + string.Concat(s.SchoolPips.Select(p => "+" + p)) + string.Concat(Enumerable.Repeat("+shadow", s.ShadowPips)), Math.Round(s.Accuracy * 100), !s.AllowedInPvP ? "no" : s.PvPLevel?.ToString() ?? "any", s.MaxCopies?.ToString() ?? "-", Mode(s.Mode),
        string.Concat(s.SelfHits.Select(e => $"self:{Show(e)} ")) + string.Concat(s.Also.Where(p => p.First).Select(p => $"{Mode(p.Mode)}: {string.Join(" ", p.Effects.Select(Show))} first & ")) + string.Join(" ", s.Effects.Select(Show))
        + string.Concat(s.Also.Where(p => !p.First).Select(p => $" & {Mode(p.Mode)}: {string.Join(" ", p.Effects.Select(Show))}"))
        + (s.CasterEffects.Count > 0 ? " | " + string.Join(" ", s.CasterEffects.Select(Show)) : "")
        + Show(s.Better) + string.Concat(s.Shares.Select(x => $" // {string.Join(" ", x.Effects.Select(Show))}{(x.CasterEffects is { } mine ? " | " + string.Join(" ", mine.Select(Show)) : "")}{Show(x.Better)}"))
        + (s is { GoesInDecks: false, Fusion: { } f } ? $" = {f.A} + {f.B} ({f.School})" : ""));

    private static string Show(Better? b) => b is null ? "" : $" || {string.Join(b.One ? "|" : "&", b.Needs.Select(Show))}: {string.Join(" ", b.Effects.Select(Show))}{string.Concat(b.Also.Select(p => $" & {Mode(p.Mode)}: {string.Join(" ", p.Effects.Select(Show))}"))}";

    /// <summary>The table says what Wizard101 says. Our PvP bans only what hits every enemy (see <see cref="PvpHouseRuleTests"/>).</summary>
    private static string ByHouseRule(string row, Spell spell)
    {
        var parts = row.Split(" / ");
        if (PvpHouseRuleTests.HurtsEveryEnemy(spell)) parts[4] = "no";
        else if (parts[4] == "no" && !PvpHouseRuleTests.HitsEveryEnemy(spell)) parts[4] = "any";
        return string.Join(" / ", parts);
    }

    [Fact]
    public void Every_card_has_the_numbers_of_the_spell_list()
    {
        Assert.Equal(226 + 83 + 128 + 27 + 56 + 36 + 18 + 101, Table.Length);
        Assert.Equal(Table.Zip(Cards.Skip(113), ByHouseRule), Cards.Skip(113).Select(Show));
        Assert.All(Pack.Spells, s => Assert.True(s.AllowedInPvE, s.Id));
    }

    /// <summary>The ones that stand in decks since 0.7.5 are fusions in Wizard101 too. Their formulas come from the notes of the rows t6 in <c>docs/spells</c>.</summary>
    [Theory]
    [InlineData("fire.crocodile-heartburn", "fire.grill-crocodile", "fire.caldera-tortoise")]
    [InlineData("fire.crocodile-tantrum", "fire.grill-crocodile", "fire.kindled-snare")]
    [InlineData("ice.lions-cold-paw", "ice.sneezing-lion", "ice.hoarfrost-snare")]
    [InlineData("ice.lions-long-sigh", "ice.sneezing-lion", "balance.muted-resolve")]
    [InlineData("storm.thunder-frogs-croak", "storm.thunder-frog", "star.wrong-shoes")]
    [InlineData("storm.thunder-frogs-leap", "storm.thunder-frog", "storm.arc-edge")]
    [InlineData("myth.ibiss-last-chapter", "myth.know-it-all-ibis", "myth.king-of-tall-tales")]
    [InlineData("myth.ibiss-plot-twist", "myth.know-it-all-ibis", "myth.hollow-snare")]
    [InlineData("life.nurse-hippos-tea", "life.nurse-hippo", "star.plant-whisperer")]
    [InlineData("life.nurse-hippos-hug", "life.nurse-hippo", "life.evergreen-mantle")]
    [InlineData("death.good-boys-chomp", "death.good-boy-of-the-tomb", "death.grave-edge")]
    [InlineData("death.good-boys-leash", "death.good-boy-of-the-tomb", "star.allergic-reaction")]
    [InlineData("balance.undecided-lizards-umbrella", "balance.undecided-lizard", "star.steady-constellation")]
    [InlineData("balance.undecided-lizards-tantrum", "balance.undecided-lizard", "star.kick-me-sign")]
    public void Older_fusions_have_their_formula_and_still_go_in_decks(string id, string a, string b)
    {
        var f = Pack.Spell(id).Fusion!;
        Assert.Equal((a, b, id.Split('.')[0], true), (f.A, f.B, f.School, f.InDecks));
        Assert.True(Pack.Spell(id).GoesInDecks);
    }

    private static string Show(ShapeKind s) => string.Join(" / ", s.Id, s.Name, s.SchoolId, s.MaxHealth, s.Cards.Count,
            string.Join(" ", s.Resist.GroupBy(r => r.Value).Select(g => $"-{P(g.Key)}%{(g.Count() == 11 ? "all" : string.Join("+", g.Select(r => r.Key)))}")) + Show(s.Modifiers),
            $"{P(s.CritChance)} {P(s.BlockChance)} {P(s.PowerPipChance)}", string.Join(" ", s.Cards.GroupBy(c => c.Id).Select(g => $"{g.Key}x{g.Count()}")));

    /// <summary>The twelve creatures of the polymorphs. Where the numbers come from: mechanics.md, section 20.</summary>
    [Fact]
    public void Every_shape_is_what_the_notes_say()
    {
        Assert.Equal(ReadTable("Shapes12.txt"), Pack.Shapes.Take(12).Select(Show));
        Assert.Equal(Pack.Shapes.Take(12).Select(s => s.Id).Order(), Pack.Spells.SelectMany(s => s.Effects).OfType<ShapeEffect>().Select(e => e.Kind.Id).Order());      // each comes with a card
        // 0.8.4.4 task 5.4: after them the Moon Hamster's 7 creatures and his 4 old-boss costumes, which only his cheats bring (their numbers: ArcBossTests in the Play tests).
        Assert.Equal(Pack.Shapes.Skip(12).Select(s => s.Id).Order(),
            Pack.BossSpells.SelectMany(s => s.Effects).OfType<RandomShapeEffect>().SelectMany(e => e.Of).Select(k => k.Id).Distinct().Order());
        var theirs = Pack.Shapes.SelectMany(s => s.Cards).Concat(Pack.Minions.SelectMany(m => m.Ways).SelectMany(w => w).SelectMany(t => t.Spells)).ToHashSet();
        Assert.All(Pack.MinionSpells, s => Assert.Contains(s, theirs));       // nobody's spell is not there
    }

    private static string Show(MinionKind m)
    {
        string Cast(Spell s) => Pack.MinionSpells.Contains(s) ? $"{s.PipCost}:{string.Join(" ", s.Effects.Select(Show))}" : s.Id;
        string Turn(MinionStep s) => s.Spells.Count == 0 ? "-"
            : s.Aim switch { MinionAim.Either => "~", MinionAim.Self => "=", _ => "" } + (s.Pick == MinionPick.New ? "new " : "") + string.Join(s.Pick == MinionPick.First ? " else " : " or ", s.Spells.Select(Cast));
        string Way(IReadOnlyList<MinionStep> way)
        {
            var turns = new List<string>();
            for (int i = 0, n; i < way.Count; i += n)
            {
                string turn = Turn(way[i]);
                n = way.Skip(i).TakeWhile(s => Turn(s) == turn).Count() is var same && same > 2 ? same : 1;
                turns.Add(turn + (n > 1 ? " x" + n : ""));
            }
            return string.Join(", ", turns);
        }
        return string.Join(" / ", m.Id, m.Name, m.SchoolId, m.Rank, m.Casts, string.Join(" | ", m.Ways.Select(Way)));
    }

    [Fact]
    public void Every_minion_casts_what_the_notes_say()
    {
        Assert.Equal(ReadTable("Minions29.txt").Concat(ReadTable("Minions18.txt")), Pack.Minions.Select(Show));
        Assert.Equal(Pack.Minions.Select(m => m.Id).Order(), Pack.Spells.SelectMany(s => s.Summons).Select(m => m.Id).Distinct().Order());       // each comes with a card
        Assert.Equal([("minion.sleepwalker", 0.85), ("minion.overdressed-bat", 0.85)], Pack.MinionSpells.Take(32).Where(s => s.Accuracy < 1).Select(s => (s.Id, s.Accuracy)));       // the ones after them belong to the shapes
        var names = Pack.MinionSpells.Select(s => s.Name).Concat(Cards.Select(s => s.Name)).ToArray();
        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Every_school_has_fusions_and_no_deck_holds_one()
    {
        Assert.Equal([16, 15, 15, 17, 15, 16, 15], new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }.Select(s => Pack.FusionsOf(s).Count(f => f is { GoesInDecks: false, VersionOf: null })));
        Assert.Equal(14, Cards.Count(s => s.Fusion is { InDecks: true }));
        Assert.All(Cards.Where(s => !s.GoesInDecks && s.ShadowPips == 0 && s.Id != "myth.cardboard-robot-talks-back"), s => Assert.NotEqual(s.SchoolId, s.Fusion!.School));       // the school that is woven in
        var dark = Cards.Where(s => s is { GoesInDecks: false, ShadowPips: 1 }).ToArray();       // six for each school, always with its own dark visitor
        Assert.Equal(42, dark.Length);
        Assert.All(dark.GroupBy(s => s.SchoolId), g => Assert.Equal((6, 1, 6), (g.Count(), g.Select(s => s.Fusion!.B).Distinct().Count(), g.Select(s => s.Fusion!.A).Distinct().Count())));
        Assert.All(dark, s => Assert.Equal((s.SchoolId, "shadow", s.SchoolId, 1), (s.Fusion!.School, Pack.Spell(s.Fusion.B).SchoolId, Pack.Spell(s.Fusion.A).SchoolId, s.CasterEffects.Count(e => e is PactEffect))));
        Assert.DoesNotContain(Pack.Decks.SelectMany(d => d.Cards.Concat(d.SideCards)), c => !Pack.AnySpell(c.SpellId)!.GoesInDecks);
    }

    [Fact]
    public void They_survive_save_and_load()
    {
        var again = ContentPackLoader.Load(ContentPackWriter.Serialize(Pack));
        ContentPackStructuralAssert.AssertEqual(Pack, again);
        Assert.Equal(Pack.Spells.Where(s => !s.ItemOnly).Skip(113).Select(Show), again.Spells.Where(s => !s.ItemOnly).Skip(113).Select(Show));      // item cards: the line above
        Assert.Equal(Pack.Shapes.Select(Show), again.Shapes.Select(Show));
    }

    [Fact]
    public void Every_id_is_its_school_and_its_name_and_no_two_cards_share_either()
    {
        Assert.Equal(788, Cards.Length);
        Assert.Equal(788 + 339 + ItemCardTests.ItemOnlySpells, Pack.Spells.Select(s => s.Id).Distinct().Count());        // C7: the item-only spells have ids of their own
        Assert.Equal(788, Pack.Spells.Where(s => !s.ItemOnly).Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());     // and their names are those of a card (ItemCardTests pins that)
        foreach (var s in Cards.Skip(113))
            Assert.Equal($"{s.SchoolId}.{s.Name.ToLowerInvariant().Replace("'", "").Replace(' ', '-')}", s.Id);
    }

    [Fact]
    public void Every_card_can_be_cast_and_does_something()
    {
        foreach (var spell in Pack.Spells.Where(s => !s.IsReshuffle && !s.IsEnchant && !s.OnlySummons && s.Id != "myth.one-eyed-security.b" && s.Mode is not (TargetMode.OwnMinion or TargetMode.EnemyMinion)))      // those: MinionCardTests
        {
            var caster = new Combatant("a", spell.SchoolId, 5000, startingPowerPips: 7);
            foreach (string school in spell.SchoolPips) caster.Pips.PowerToSchool(school);
            for (int i = 0; i < spell.ShadowPips; i++) caster.Pips.AddShadow();
            var friend = new Combatant("b", "life", 5000);
            Combatant[] enemies = [new("x", "fire", 5000, startingPips: 7), new("y", "ice", 5000)];
            var duel = new DuelState([caster, friend], enemies);
            var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
            // Something of every kind to heal, steal, set off, hand over and clean up, put there by helpers with pips of their own.
            void Put(string id, Combatant on) => resolver.Cast(duel, new Combatant("h", "fire", 5000, startingPowerPips: 7), Pack.Spell(id), on);
            foreach (var c in new[] { caster, friend })
                foreach (string id in new[] { "fire.cinder-strike", "fire.smolder", "death.dull-scythe", "fire.kindled-snare", "life.morning-dew", "ice.bastion-pane", "balance.even-edge" }) Put(id, c);
            foreach (var e in enemies)
                foreach (string id in new[] { "fire.smolder", "life.morning-dew", "balance.even-edge", "ice.bastion-pane", "death.dull-scythe" }) Put(id, e);

            var aura = new Spell("aura", "aura", "star", 0, 1, TargetMode.Self, [new AuraEffect(0.01, 0, 9)]);
            foreach (var c in new[] { caster, friend }.Concat(enemies)) resolver.Cast(duel, c, aura, c);
            var paying = spell.AllEffects.Any(e => e is PipsEffect or StealEffect) ? null : caster;      // the pips it costs are no change
            string before = State(duel, paying);
            var target = spell.Mode switch { TargetMode.Self or TargetMode.AllAllies => caster, TargetMode.SelfOrAlly or TargetMode.OtherAlly => friend, _ => enemies[0] };
            resolver.Cast(duel, caster, spell, target);
            Assert.True(before != State(duel, paying), $"{spell.Id} changed nothing");
        }
    }

    [Fact]
    public void Every_enchant_goes_on_a_card_and_changes_it()
    {
        var enchants = Pack.Spells.Where(s => s.IsEnchant).ToArray();
        Assert.Equal(27 + 5, enchants.Length);        // and 5 item cards of levels 55 to 180
        foreach (var enchant in enchants)
        {
            var e = (EnchantEffect)enchant.Effects[0];
            var made = Pack.Spells.Select(s => (Was: s, Is: e.On(s))).Where(m => m.Is is not null).ToArray();
            Assert.True(e.From is null ? made.Length >= 10 : made.Length == 1, $"{enchant.Id} fits {made.Length} cards");
            Assert.All(made, m => Assert.NotEqual(m.Was.ForPips(5) with { Enchant = e }, m.Is!.ForPips(5) with { Enchant = e }));   // an X card gets it when it is cast
            if (e.Into is { } into) Assert.DoesNotContain(Pack.Spells, s => s.Id == into.Id || s.Name == into.Name);
        }
    }

    private static string State(DuelState duel, Combatant? paying) =>
        string.Join(";", duel.TeamA.Concat(duel.TeamB).Select(c => $"{c.Health}:{c.Shape?.Kind.Id}:{(c == paying ? "" : $"{c.Pips.PlainPips}:{c.Pips.PowerPips}:{c.Pips.ShadowPips}")}:{string.Join(",", c.Effects.Select(e => $"{e.Kind}{e.Remaining}{e.Percent}{e.Schools.Count}{string.Concat(e.Modifiers)}"))}")) + duel.Global?.SpellId;
}
