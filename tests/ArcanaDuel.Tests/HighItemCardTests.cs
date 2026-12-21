using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The 399 item cards of the gear of levels 55 to 180 (0.8.4.4, tasks 3.2 and 3.3), written by tools/make-item-cards.py. What is expected here is written by hand from the site's text in
/// docs/w101-reference/item-cards.md, not from what the script made. The side by side list with the site's text is docs/v0845-handoffs/phase3-cards-side-by-side.md.
/// </summary>
public class HighItemCardTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly string Root = FindRoot();

    /// <summary>The item cards of levels 5 to 50 are the ones the plan calls "use"; every other number is one of the new cards.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Ids = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Root, "tools", "item-card-ids.json")))!;
    internal static readonly Spell[] New = Pack.Spells.Where(s => s.ItemOnly).Skip(ItemCardTests.LowItemSpells).ToArray();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArcanaDuel.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void All_640_numbers_of_the_site_have_a_card_and_every_new_card_has_a_number()
    {
        Assert.Equal(640, Ids.Count);
        Assert.All(Ids.Values, id => Assert.NotNull(Pack.Spells.SingleOrDefault(s => s.Id == id)));
        Assert.Equal(399, New.Length);
        Assert.All(New, s => Assert.Contains(s.Id, Ids.Values));
        Assert.Equal(399 + 152, Ids.Values.Distinct().Count());
    }

    [Fact]
    public void Every_new_card_comes_only_from_gear_and_wears_a_drawing_that_is_there()
    {
        Assert.All(New, s =>
        {
            Assert.True(s.ItemOnly);
            Assert.StartsWith("item.", s.Id);
            Assert.Null(s.Level);
            Assert.Null(s.PvPLevel);
            Assert.Null(s.VersionOf);
            if (s.LooksLike is { } look) Assert.True(Pack.Spell(look) is { LooksLike: null, VersionOf: null }, $"{s.Id} looks like {look}");
        });
        Assert.Equal(54 + 1, New.Count(s => s.LooksLike is null));          // 54 drawings of their own and one for the hits of shadow
        Assert.Equal("item.shadow.night-light-slam", Assert.Single(New, s => s.LooksLike is null && s.SchoolId == "shadow" && s.PipCost == 0 && s.IsDamaging).Id);
    }

    [Fact]
    public void No_two_cards_are_the_same_and_a_new_name_is_used_once()
    {
        Assert.Equal(New.Length, New.Select(s => $"{s.Name}/{s.PipCost}/{s.Accuracy}/{s.Mode}/{string.Join(',', s.SchoolPips)}/{What(s)}").Distinct().Count());
        var ours = Pack.Spells.Where(s => !s.ItemOnly).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = New.Where(s => !ours.Contains(s.Name)).Select(s => s.Name).ToArray();
        Assert.Equal(88 + 77, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(New.Where(s => ours.Contains(s.Name)), s => Assert.Equal(Pack.Spell(s.LooksLike!).Name, s.Name));       // a version of ours has its name and its drawing
    }

    [Theory]        // the table "New wand hits" of item-cards.md, damage by column; "-" where there is none
    [InlineData("fire", "Oven Wallop|Oven Clobber|Oven Smash|Oven Slam|Chimney Whomp|Chimney Wallop|Chimney Clobber|Chimney Smash|-|Fireworks Whomp|Fireworks Wallop|Fireworks Clobber")]
    [InlineData("ice", "Slush Wallop|Slush Clobber|Slush Smash|Slush Slam|Icebox Whomp|Icebox Wallop|Icebox Clobber|Icebox Smash|-|Snowplow Whomp|Snowplow Wallop|Snowplow Clobber")]
    [InlineData("storm", "Thunderclap Wallop|Thunderclap Clobber|Thunderclap Smash|Thunderclap Slam|Lamp Post Whomp|Lamp Post Wallop|Lamp Post Clobber|Lamp Post Smash|Lamp Post Slam|Power Line Whomp|Power Line Wallop|Power Line Clobber")]
    [InlineData("myth", "Moral Wallop|Moral Clobber|Moral Smash|Moral Slam|Fairy Tale Whomp|Fairy Tale Wallop|Fairy Tale Clobber|Fairy Tale Smash|-|Bookshelf Whomp|Bookshelf Wallop|Bookshelf Clobber")]
    [InlineData("life", "Thorn Wallop|Thorn Clobber|Thorn Smash|Thorn Slam|Cactus Whomp|Cactus Wallop|Cactus Clobber|Cactus Smash|Cactus Slam|Tree Trunk Whomp|Tree Trunk Wallop|Tree Trunk Clobber")]
    [InlineData("death", "Tombstone Wallop|Tombstone Clobber|Tombstone Smash|Tombstone Slam|Attic Whomp|Attic Wallop|Attic Clobber|Attic Smash|-|Catacomb Whomp|Catacomb Wallop|Catacomb Clobber")]
    [InlineData("balance", "Counterweight Wallop|Counterweight Clobber|Counterweight Smash|Counterweight Slam|Seesaw Whomp|Seesaw Wallop|Seesaw Clobber|Seesaw Smash|-|Pyramid Whomp|Pyramid Wallop|Pyramid Clobber")]
    [InlineData("shadow", "-|-|-|Night-Light Slam|Curtain Whomp|Curtain Wallop|Curtain Clobber|Curtain Smash|Curtain Slam|Midnight Whomp|Midnight Wallop|Midnight Clobber")]
    public void The_wand_hits(string school, string names)
    {
        int[] damage = { 120, 130, 135, 140, 145, 150, 155, 160, 165, 170, 175, 180 };
        var list = names.Split('|');
        Assert.Equal(12, list.Length);
        for (int i = 0; i < 12; i++)
            if (list[i] != "-")
            {
                var hit = Assert.Single(New, s => s.Name == list[i]);
                Assert.Equal((school, 0, 1.0, TargetMode.SingleEnemy, $"hit {damage[i]} {school}"), (hit.SchoolId, hit.PipCost, hit.Accuracy, hit.Mode, What(hit)));
                Assert.Empty(hit.CasterEffects);
            }
    }

    /// <summary>The 77 other new cards: name | school | pips | accuracy | target | what it does. X = an X card, s = shadow pips, "P" in front = protected.</summary>
    private const string Others = """
        All the Weather at Once | balance | 3 | 100 | Self | global +25 damage fire +25 damage ice +25 damage storm
        Audit for Everybody | balance | 0 | 100 | AllEnemies | trap 35
        Crocodile Tooth Edge | balance | 0 | 100 | SelfOrAlly | blade 35
        Crocodile Tooth Skewer | balance | 2 | 100 | Self | blade 35, Pierce +10
        Group Eye Test | balance | 2 | 100 | AllAllies | Accuracy +25, Pierce +5
        Hands from Every Direction | balance | 6 | 85 | AllAllies | heal 85, hot 870 in 3
        Horse Who Collects Quarters | balance | 3 | 85 | SingleEnemy | hit 105 balance, steal 1 Pip
        Knife Juggling Class | balance | 3 | 100 | AllAllies | one of (blade 45 fire / blade 45 ice / blade 45 storm / blade 45 myth / blade 45 life / blade 45 death / blade 45), one of (blade 45 fire / blade 45 ice / blade 45 storm / blade 45 myth / blade 45 life / blade 45 death / blade 45)
        Laminated Even Edge | balance | 1 | 100 | SelfOrAlly | P blade 30
        Laminated Warband Edge | balance | 2 | 100 | AllAllies | P blade 25
        Nap on the Alarm Clock | balance | 2 | 85 | Self | stun 1, heal 525
        Overpowered Flashlight | balance | 1 | 100 | AllAllies | by school (balance: blade 15; death: blade 25; life: blade 25; storm: blade 25) + AllEnemies: by school (balance: trap 15; fire: trap 25; ice: trap 25; myth: trap 25)
        Paint Can Accident | balance | X | 95 | Self | blade 5
        Secret Agent Hamster with a Cold | balance | 5 | 85 | SingleEnemy | hit 430-510 balance
        Three-Way Story Mirror | balance | 0 | 100 | SingleEnemy | one of (balance to life / balance to death / balance to myth)
        Three-Way Weather Mirror | balance | 0 | 100 | SingleEnemy | one of (balance to fire / balance to ice / balance to storm)
        Wet Blanket for Everybody | balance | 3 | 90 | AllEnemies | weakness 30, Accuracy -55
        Whole-House Light Switch Prank | balance | 2 | 75 | AllEnemies | for 1 AnyAura: (hit 535 balance)
        Acorn Squire's Ghost | death | 2 | 85 | SingleEnemy | hit 180-220 death
        Angel on the Night Shift | death | 7 | 85 | AllEnemies | hit 380-480 death, Healing -65
        Crane in a Pilgrim Hat | death | 3 | 85 | SingleEnemy | hit 225 death, detonate 1 at 100
        False Epitaphs for Everybody | death | 1 | 100 | AllEnemies | trap 75 + me: trap 75
        Grandma's Kiss | death | 6 | 100 | AllAllies | first me: hit 1000 moon + heal 750
        Laminated Grave Edge | death | 1 | 100 | SelfOrAlly | P blade 45 death
        Retired Secret Agent Hamster | death | 6 | 85 | SingleEnemy | hit 490 death, weakness 25
        Team-Building Seance | death | 3 | 100 | AllAllies | first me: hit 1200 moon + blade 35
        Three Graveyard Fences | death | 0 | 95 | SelfOrAlly | shield 25 death, shield 25 death, shield 25 death
        All the Fireworks at Once | fire | 6 | 85 | AllEnemies | detonate 99 at 200 + AllAllies: detonate 99 at 200
        Giant with Heartburn | fire | 7 | 75 | AllEnemies | hit 650 fire, dispel fire
        Kindled Snares for Everybody | fire | 0 | 100 | AllEnemies | trap 30 fire
        Rocket Man in Pajamas | fire | 3 | 75 | SingleEnemy | hit 315 fire + me: open 1 of another school at 50
        Two Warm-Handed Thieves | fire | 2 | 90 | SingleEnemy | steal 2 Charm
        Bull on Ice Skates | ice | 5 | 80 | SingleEnemy | hit 70 ice, hit 620 ice
        Dragon in an Igloo | ice | 7 | 80 | SingleEnemy | hit 600-700 ice, dispel ice, dispel ice
        Duck with a Torn Shirt | ice | 3 | 80 | SingleEnemy | hit 210 ice + me: 99 heals 1 longer
        Family-Size Bastion Pane | ice | 3 | 100 | AllAllies | shield 55
        Laminated Rime Edge | ice | 1 | 100 | SelfOrAlly | P blade 45 ice
        Snowball Ambush | ice | 3 | 80 | AllEnemies | hit 185 ice, trap 20 ice
        Three Snow Fences | ice | 0 | 95 | SelfOrAlly | shield 25 ice, shield 25 ice, shield 25 ice
        Two Borrowed Coats | ice | 3 | 80 | SingleEnemy | steal 2 Ward
        False Get-Well Card | life | 1 | 100 | SingleEnemy | trap 75 life + me: trap 20
        Halo Traded for Soup | life | 2 | 90 | Self | for 1 AnyAura: (heal 500)
        Laminated Thorn Edge | life | 1 | 100 | SelfOrAlly | P blade 45 life
        Rooster in a Cape | life | 3 | 90 | SingleEnemy | hit 100 life + AllAllies: pips 1
        Talking Tree with Soup | life | 6 | 90 | SelfOrAlly | heal 1200
        Three Garden Fences | life | 0 | 95 | SelfOrAlly | shield 25 life, shield 25 life, shield 25 life
        Vitamin Rain | life | 8 | 90 | AllAllies | heal 420, hot 1230 in 5
        Moon Cheese Edge | moon | 1 | 100 | SelfOrAlly | blade 35 ice, blade 35 death, blade 35 myth
        Moon Cheese Plate | moon | 0 | 100 | SelfOrAlly | shield 50 death, shield 50 ice, shield 50 myth
        Moon Cheese Snare | moon | 1 | 100 | SingleEnemy | trap 25 death, trap 25 ice, trap 25 myth
        Professor Fuzzball | moon | 4 | 100 | SingleEnemy | hit 480 myth, stun 1
        Acorn Squire Tells a Fib | myth | 2 | 80 | SingleEnemy | hit 90 myth + me: pacify 1
        Barbarian Between Meals | myth | 3 | 80 | SingleEnemy | hit 245 myth + me: step 2 is +40 and +30 taken in 4 rounds, step 3 is +40 and +0 taken in 4 rounds, every 2nd pip double
        Laminated Mosaic Edge | myth | 1 | 100 | SelfOrAlly | P blade 40 myth
        Saucepan Breastplate | myth | 4 | 100 | Self | absorb 500
        Suitcase Mix-Up | myth | 8 | 100 | SingleEnemy | swap all
        Three-Story Fence | myth | 0 | 95 | SelfOrAlly | shield 25 myth, shield 25 myth, shield 25 myth
        Blackout Edge | shadow | 0 | 100 | SelfOrAlly | blade 30 shadow
        Blackout Plate | shadow | 0 | 100 | SelfOrAlly | shield 60 shadow
        Blackout Snare | shadow | 0 | 100 | SingleEnemy | trap 25 shadow
        Snack from the Shadows | shadow | 0s1 | 95 | SelfOrAlly | power pips 1, pips 1
        Gold Star Edge | star | 1 | 100 | SelfOrAlly | blade 35 life, blade 35 death, blade 35 storm
        Gold Star Plate | star | 0 | 100 | SelfOrAlly | shield 50 life, shield 50 death, shield 50 storm
        Balloon on a Sweater | storm | X | 100 | Self | Critical +7 storm
        Detective Basset | storm | 3 | 70 | SingleEnemy | hit 130 storm + me: one of (hot 150 in 3 / hot 200 in 4 / hot 250 in 5)
        Dragon Who Swallowed a Toaster | storm | 7 | 70 | SingleEnemy | hit 900-1000 storm, Accuracy -50
        Fresh Socks, Three Pairs | storm | 0 | 100 | SelfOrAlly | cleanse 3 Charm
        Fresh Socks, Two Pairs | storm | 0 | 100 | SelfOrAlly | cleanse 2 Charm
        Mystery Shower | storm | 4 | 100 | SelfOrAlly | one of (heal 100 / heal 400 / for nothing: (heal 1000, cleanse 1 Charm))
        Overstuffed Sewing Kit | storm | 2 | 100 | AllAllies | blade 30 and 5 for each charm, at most 5
        Ram in a Hurricane | storm | 4 | 70 | AllEnemies | hit 715-755 storm
        Unplugged Heating Pad | storm | 1 | 100 | SingleEnemy | for 1 HealOverTime: ()
        Waterlogged Genie | storm | 7 | 70 | SingleEnemy | hit 875 storm, weakness 90
        Extra Padding | sun | 0 | 100 | Self | enchant shield 10
        Sunscreen Edge | sun | 1 | 100 | SelfOrAlly | blade 35 myth, blade 35 life, blade 35 fire
        Sunscreen Plate | sun | 0 | 100 | SelfOrAlly | shield 50 myth, shield 50 life, shield 50 fire
        Sunscreen Snare | sun | 1 | 100 | SingleEnemy | trap 25 myth, trap 25 life, trap 25 fire
        """;

    [Fact]
    public void The_77_other_new_cards_do_what_the_site_says()
    {
        var lines = Others.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(77, lines.Length);
        Assert.Equal(77, lines.Select(l => l.Split(" | ")[0]).Distinct().Count());
        var wrong = new List<string>();
        foreach (string line in lines)
        {
            var s = Assert.Single(New, s => s.Name == line.Split(" | ")[0]);
            string pips = s.IsX ? "X" : s.PipCost + (s.ShadowPips > 0 ? $"s{s.ShadowPips}" : "");
            string got = $"{s.Name} | {s.SchoolId} | {pips} | {Math.Round(s.Accuracy * 100)} | {s.Mode} | {What(s)}";
            if (got != line || s.SchoolPips.Count > 0) wrong.Add($"{line}\n  is {got}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Theory]        // a sample of the 234 versions, by hand from the table "Our cards with other numbers": one of each kind of text, the odd ones of the notes included
    [InlineData("item.ice.coat-check-thief.b", 2, 80, "push 3 Charm, hit 335 ice")]
    [InlineData("item.balance.clockwork-arbiter.b", 4, 85, "hit 345 balance, swap 1 HealOverTime")]
    [InlineData("item.life.scout-trading-post.b", 3, 90, "hit 345 life, push 2 OverTime")]
    [InlineData("item.ice.landlord-in-january.b", 10, 80, "hit 870 ice + me: 4 times for 1 my HelpfulWard: (power pips 1)")]
    [InlineData("item.myth.twice-told-knight.b", 5, 80, "hit 55 myth, hit 370 myth, 4 times for 1 HelpfulWard: (trap 40 myth)")]
    [InlineData("item.myth.twice-told-knight.c", 5, 80, "4 times for 1 HelpfulWard, me: (shield 50), hit 55 myth, hit 370 myth")]
    [InlineData("item.ice.sticky-fingered-walrus.b", 4, 80, "for 1 HelpfulAura, me: (shield 80 target (70 for balance)), hit 335 ice")]
    [InlineData("item.ice.glacier-ram.c", 4, 80, "hit 325 ice, for 1 HelpfulAura: (trap 45 ice, trap 45 ice)")]
    [InlineData("item.ice.creeping-chill.b", 5, 80, "hit 410 ice, 4 times for 1 HelpfulCharm, me: (shield 55 target (45 for balance))")]
    [InlineData("item.myth.lighthouse-keepers-cat", 2, 80, "hit 430 myth, by school (balance: trap 30; death: trap 35 caster; fire: trap 35 caster; ice: trap 35 caster; life: trap 35 caster; myth: trap 35 caster; storm: trap 35 caster)")]
    [InlineData("item.death.three-day-flu", 1, 90, "Healing -25, Healing -25, Healing -25")]
    [InlineData("item.star.too-much-coffee", 0, 100, "aura +35 and +45 taken in 4 rounds, step 1")]
    [InlineData("item.life.spare-life-in-the-drawer", 5, 100, "guardian 20")]
    [InlineData("item.storm.battery-breakfast", 1, 100, "blade 12 storm")]
    [InlineData("item.death.blood-drive", 3, 100, "first me: hit 225 moon + heal 750")]
    public void A_version_has_the_numbers_of_the_site(string id, int pips, int accuracy, string what)
    {
        var s = Pack.Spell(id);
        Assert.Equal((pips, accuracy, what), (s.PipCost, (int)Math.Round(s.Accuracy * 100), What(s)));
    }

    [Fact]
    public void The_coffee_auras_have_their_steps()
    {
        Assert.Equal("aura +30 and +40 taken in 4 rounds, step 1", What(Pack.Spell("star.too-much-coffee")));
        Assert.Equal("aura +40 and +30 taken in 4 rounds, step 2", What(Pack.Spell("star.way-too-much-coffee")));
        Assert.Equal(1, Pack.Spells.Count(s => s.Id == "item.star.too-much-coffee") - Pack.Spells.Count(s => s.Id.StartsWith("item.star.way-too")));        // the site has no other numbers of the second
    }

    [Fact]
    public void The_old_item_piece_gives_the_bucket_of_55_percent_and_decks_keep_the_normal_one()
    {
        Assert.Equal("Accuracy -55", What(Pack.Spell("item.balance.bucket-on-the-head")));
        Assert.Equal("Accuracy -45", What(Pack.Spell("balance.bucket-on-the-head")));
        var gear = Pack.Gear.Where(g => g.ItemCards.Any(c => c.SpellId.EndsWith("bucket-on-the-head"))).ToArray();
        Assert.Equal("item.balance.bucket-on-the-head", Assert.Single(Assert.Single(gear).ItemCards).SpellId);
        Assert.Contains(Pack.Decks, d => d.Cards.Any(c => c.SpellId == "balance.bucket-on-the-head"));
        Assert.All(Pack.Decks, d => Assert.All(d.Cards.Concat(d.SideCards), c => Assert.False(c.SpellId.StartsWith("item."))));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Every_new_card_is_cast_in_a_duel_and_does_something(int side)
    {
        var wrong = New.Where(s => !s.IsEnchant).Select(s => (s.Id, Is: Played(s, side))).Where(x => x.Is is not null).Select(x => $"{x.Id}: {x.Is}").ToArray();
        Assert.True(wrong.Length == 0, $"{side} against {side}:\n{string.Join("\n", wrong)}");
    }

    [Fact]
    public void The_enchants_change_a_card()
    {
        string On(string enchant, string card) => ((EnchantEffect)Pack.Spell(enchant).Effects[0]).On(Pack.Spell(card)) is { } changed ? $"{changed.Accuracy} {What(changed)}" : "does not fit";
        Assert.Equal("1 shield 60", On("item.sun.extra-padding", "ice.bastion-pane"));
        Assert.Equal("0.75 hit 595-655 fire", On("item.sun.bathtub-of-hot-sauce", "fire.cinder-strike"));
        Assert.Equal("0.75 hit 610-670 fire", On("item.sun.swimming-pool-of-hot-sauce", "fire.cinder-strike"));
        Assert.Equal("0.75 hit 530-590 fire", On("item.sun.bucket-of-hot-sauce", "fire.cinder-strike"));
        Assert.StartsWith("1.1 hit 295-355 fire", On("item.sun.giant-toothpick", "fire.cinder-strike"));
        Assert.Equal(5, New.Count(s => s.IsEnchant));
    }

    /// <summary>Null when the card was cast in a duel of wizards with pips, mana and one of everything that can hang on them, and changed something at that moment; else what went wrong.</summary>
    private static string? Played(Spell card, int side)
    {
        if (card.Mode == TargetMode.OwnMinion) side = Math.Min(side, 3);          // four wizards leave no place for a minion
        string school = card.SchoolId is "sun" or "moon" or "star" or "shadow" ? "fire" : card.SchoolId;
        Combatant Wizard(string name, string of) { var w = new Combatant(name, of, 9000, startingPowerPips: 5); w.GiveMana(100000); return w; }
        var mine = Enumerable.Range(0, side).Select(i => Wizard($"a{i}", school)).ToArray();
        var theirs = Enumerable.Range(0, side).Select(i => Wizard($"b{i}", "ice")).ToArray();
        var duel = new DuelState(mine, theirs);
        var things = new Spell("dress", "dress", "fire", 0, 1.0, TargetMode.SelfOrAlly, [new DamageEffect(2000), new BladeEffect(0.2), new BladeEffect(0.1, ["storm"]), new WeaknessEffect(0.1), new ShieldEffect(0.1), new ShieldEffect(0.2),
            new ShieldEffect(0.3), new ShieldEffect(0.4), new TrapEffect(0.2), new TrapEffect(0.1), new HotEffect(10, 9), new DotEffect(10, 9), new AuraEffect(0.1, 0.1, 20) { Step = 1 }, new PipsEffect(2) { School = Spell.TargetSchool }, new PipsEffect(1) { Shadow = true }]);
        foreach (var w in mine.Concat(theirs)) new TurnResolver(ScriptedRandom.AlwaysHit).CastAt(duel, w, things, [w]);

        var me = mine[0];
        var friend = mine[^1];
        string before = "", after = "";
        bool cast = false;
        string Picture() => string.Join("|", mine.Concat(theirs).Concat(DuelState.MinionsOf(me)).Select(c => $"{c.Name} {c.Health} {(c == me ? "" : c.Pips)} {string.Join(',', c.Effects)} {c.Threat} {c.Beguiler?.Name} {c.Confused}"));
        var player = new Asked(() =>
        {
            if (cast) return DuelAction.Pass;
            if (card.Mode == TargetMode.OwnMinion && me.Minion is null) return DuelAction.Cast(Pack.Spell("life.overworked-fairy"), me);
            before = Picture();
            if (card.Mode is TargetMode.SelectedEnemies) return DuelAction.CastOn(card, theirs);
            if (card.Mode is TargetMode.SelectedAllies) return DuelAction.CastOn(card, mine);
            return DuelAction.Cast(card, card.Mode switch { TargetMode.SingleEnemy => theirs[0], TargetMode.OwnMinion => me.Minion, TargetMode.SelfOrAlly => friend, TargetMode.Self => me, _ => null });
        });
        var controllers = mine.Concat(theirs).ToDictionary(w => w, w => w == me ? (IDuelController)player : new Asked(() => DuelAction.Pass));
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, controllers, maxRounds: 30, onEvent: e =>
        {
            if (e is not DuelEvent.SpellCast { Result: var r } || r.Caster != me || r.Spell.Id != card.Id || cast) return;
            cast = r.Outcome == CastOutcome.Resolved;
            after = Picture();
        });
        bool pipsOnly = side == 1 && card.Effects.All(e => e is PipsEffect);             // their own pips, which the cost changes too
        return !cast ? "not cast" : before == after && !pipsOnly ? "nothing changed" : null;
    }

    private sealed class Asked(Func<DuelAction> what) : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => what(); }

    [Fact]
    public void The_words_of_the_longest_cards_say_a_thing_once()
    {
        string Signs(string id) => string.Join(" | ", ArcanaDuel.Play.CardSigns.Lines(Pack.Spell(id))).Replace('\u00a0', ' ');
        string Words(string id) => string.Join(" | ", ArcanaDuel.Play.CardText.LineTexts(Pack.Spell(id))).Replace('\u00a0', ' ');
        Assert.Contains("+45% {fire}, {ice}, {storm}, {myth}, {life}, {death} or any {blade} \u00d72", Signs("item.balance.knife-juggling-class"));
        Assert.Contains("Convert {balance}{damage} to {life}, {death} or {myth}{damage}", Signs("item.balance.three-way-story-mirror"));
        Assert.Contains("100 {heal}, 400 {heal} or 1000 {heal} + Remove", Signs("item.storm.mystery-shower"));
        Assert.Contains("Detonate all", Signs("item.fire.all-the-fireworks-at-once"));
        Assert.Contains("Sets off all damage over time", Words("item.fire.all-the-fireworks-at-once"));
        Assert.Contains("adds 1 round to all your heals over time", Words("item.ice.duck-with-a-torn-shirt"));
        Assert.Contains("Stops their next 2 Ice spells. Their pips are lost", Words("item.ice.dragon-in-an-igloo"));
        Assert.Equal(1, Words("item.myth.lighthouse-keepers-cat").Split("If your school is Fire, Ice, Storm, Myth, Life, or Death:").Length - 1);
        // CONTROL: one prism and one burn keep their words.
        Assert.Contains("Sets off the newest damage over time", Words("item.death.crane-in-a-pilgrim-hat"));
    }

    [Fact]
    public void A_blade_that_is_protected_takes_no_second_protection()
    {
        var protect = new EnchantEffect { Protects = Protection.Helpful };
        Assert.NotNull(protect.On(Pack.Spell("item.balance.even-edge")));
        Assert.Null(protect.On(Pack.Spell("item.balance.laminated-even-edge")));
    }

    /// <summary>Writes docs/v0845-handoffs/phase3-cards-side-by-side.md from the loaded card file and the site's data, when WIZARDS_SIDE_BY_SIDE is set (the list is for reading by eye).</summary>
    [Fact]
    public void Side_by_side_list()
    {
        if (Environment.GetEnvironmentVariable("WIZARDS_SIDE_BY_SIDE") is null) return;
        using var site = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "docs", "research", "wizbuilder-scratch", "wb-item-cards.json")));
        var numbers = Ids.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToArray());
        var text = new System.Text.StringBuilder("# The 399 item cards beside the site's text\n\nWritten by `HighItemCardTests.Side_by_side_list` from the loaded card file; the right side is what the game says on the card. `|` in the site's text parts its lines.\n");
        foreach (var s in New)
        {
            var c = site.RootElement.GetProperty(numbers[s.Id][0]);
            string cost = string.Join(" + ", c.GetProperty("pips")[0].EnumerateObject().Select(p => $"{p.Value} {p.Name.Replace('_', ' ')}"));
            string ours = string.Join(" + ", new[] { s.IsX ? "X" : $"{s.PipCost} pips" }.Concat(s.SchoolPips.Select(p => $"1 {p}")).Concat(s.ShadowPips > 0 ? [$"{s.ShadowPips} shadow"] : []));
            text.Append($"\n**{s.Name}** `{s.Id}`{(s.AllowedInPvP ? "" : " (not in PvP)")}\n- site ({c.GetProperty("name").GetString()}, {numbers[s.Id][0]}): {(cost == "" ? "0 pips" : cost)}, {c.GetProperty("accuracy")}%: {string.Join(" | ", c.GetProperty("lines").EnumerateArray().Select(l => l.GetString()))}\n")
                .Append($"- ours: {ours}, {Math.Round(s.Accuracy * 100)}%, {s.Mode}: {string.Join(" | ", ArcanaDuel.Play.CardText.LineTexts(s))}\n");
        }
        File.WriteAllText(Path.Combine(Root, "docs", "v0845-handoffs", "phase3-cards-side-by-side.md"), text.ToString());
    }

    // ---------------- a card in short words, for the tables above ----------------
    internal static string What(Spell s)
    {
        string Say(IEnumerable<SpellEffect> effects) => string.Join(", ", effects.Select(e => (s.Protects == Protection.None ? "" : "P ") + One(e, s.SchoolId)));
        return (s.SelfHits.Count == 0 ? "" : $"first me: {Say(s.SelfHits)} + ") + Say(s.Effects) + string.Concat(s.Also.Select(a => $" + {a.Mode}: {Say(a.Effects)}"))
               + (s.CasterEffects.Count == 0 ? "" : $" + me: {Say(s.CasterEffects)}") + string.Concat(s.Shares.Select(x => " / " + Say(x.Effects)))
               + (s.Better is { } better ? $" or better {Say(better.Effects)}" : "");
    }

    private static string P(double percent) => Math.Round(percent * 100, 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static string Plus(double percent) => (percent < 0 ? "" : "+") + P(percent);
    private static string Of(IReadOnlyCollection<string>? schools) => schools is null || schools.Count == 0 ? "" : " " + string.Join("/", schools);

    private static string One(SpellEffect effect, string school)
    {
        string All(IEnumerable<SpellEffect> effects) => string.Join(", ", effects.Select(e => One(e, school)));
        return effect switch
        {
            DamageEffect d => $"hit {(d.Min == d.Max ? d.Min : $"{d.Min}-{d.Max}")} {d.School ?? school}" + (d.DrainPercent is > 0 ? $" drain {P(d.DrainPercent)}" : ""),
            HealEffect h => $"heal {h.Amount}",
            HotEffect h => $"hot {h.Total} in {h.Ticks}",
            DotEffect d => $"dot {d.Total} in {d.Ticks}",
            BladeEffect b => $"blade {P(b.Percent)}{Of(b.Schools)}" + (b.PerCharm > 0 ? $" and {P(b.PerCharm)} for each charm, at most {b.MostCharms}" : ""),
            WeaknessEffect w => $"weakness {P(w.Percent)}{Of(w.Schools)}" + (w.OnBalance is { } o ? $" ({P(o)} for balance)" : ""),
            ShieldEffect w => $"shield {P(w.Percent)}{Of(w.Schools)}" + (w.OnBalance is { } o ? $" ({P(o)} for balance)" : ""),
            TrapEffect t => $"trap {P(t.Percent)}{Of(t.Schools)}",
            CharmEffect c => $"{c.Stat} {Plus(c.Percent)}{Of(c.Schools)}",
            GlobalEffect g => "global " + string.Join(" ", g.Modifiers.Select(m => $"{Plus(m.Percent)} {m.Stat.ToString().ToLowerInvariant()} {m.School}")),
            AuraEffect a => $"aura {Aura(a)}" + (a.Step > 0 ? $", step {a.Step}" : ""),
            AuraStepEffect a => string.Join(", ", a.Steps.Select(x => $"step {x.Step} is {Aura(x)}" + (x.DoublePipEvery > 0 ? $", every {x.DoublePipEvery}nd pip double" : ""))),
            StealEffect x => $"steal {x.Count} {x.What}",
            PushEffect x => $"push {x.Count} {x.What}",
            CleanseEffect x => $"cleanse {x.Count} {x.What}",
            SwapEffect x => $"swap {x.Count} {x.What}",
            SwapAllEffect => "swap all",
            StunEffect x => $"stun {x.Rounds}",
            PipsEffect x => $"{(x.Power ? "power " : "")}pips {x.Count}",
            PrismEffect x => $"{x.From} to {x.To}",
            AbsorbEffect x => $"absorb {x.Amount}",
            CounterEffect x => $"dispel {x.School}",
            DetonateEffect x => $"detonate {x.Count} at {P(x.Percent)}",
            LengthenEffect x => $"{x.Count} {(x.Heal ? "heals" : "burns")} {x.Rounds} longer",
            OpenBladesEffect x => $"open {x.Count}{(x.OtherSchoolOnly ? " of another school" : "")} at {P(x.Strength)}",
            ThreatEffect x => x.Rounds < 0 ? $"pacify {-x.Rounds}" : $"taunt {x.Rounds}",
            GuardianEffect x => $"guardian {P(x.Percent)}",
            EnchantEffect x => $"enchant shield {P(x.Shield)}",
            CasterSchoolEffect x => $"by school ({string.Join("; ", x.BySchool.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {All(p.Value)}"))})",
            OneOfEffect x => $"one of ({string.Join(" / ", x.Of.Select(e => One(e, school)))})",
            TradeEffect t => (t.Times > 1 ? $"{t.Times} times " : "") + "for " + (t.Needs.Count == 0 ? "nothing" : string.Join(" and ", t.Needs.Select(n => $"{n.Count} {(n.OnCaster ? "my " : "")}{n.What}")))
                             + (t.ToCaster ? ", me" : "") + $": ({All(t.Then)})",
            _ => effect.ToString(),
        };
    }

    private static string Aura(AuraEffect a)
    {
        double Sum(bool incoming) => a.Modifiers.Where(m => m.Stat == Stat.Damage && m.Incoming == incoming).Sum(m => m.Percent);
        return $"{Plus(Sum(false))} and {Plus(Sum(true))} taken in {a.Rounds} rounds";
    }
}
