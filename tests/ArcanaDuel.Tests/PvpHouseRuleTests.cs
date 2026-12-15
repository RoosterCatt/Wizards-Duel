using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The user's rule of 2026-12-03: "Only ban AOE's from pvp for now." Wizard101 bans more; what it says about each card stays in
/// docs/spells and docs/card-sources.md. To go back, give the cards below "pvp": false again.</summary>
public sealed class PvpHouseRuleTests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Pack = SampleContent.StarterPackNoLanes;

    /// <summary>Banned by Wizard101, allowed here.</summary>
    private static readonly string[] AllowedByUs =
    {
        "storm.sever-charm", "storm.loosened-grip", "life.evergreen-mantle", "death.creeping-rot",
        "fire.kiln-sentinel", "ice.hoarbank-sentinel", "ice.creeping-chill", "storm.lodestone-sentinel",
        "myth.dumbstruck", "myth.inkstone-sentinel", "life.honeydew-draught", "life.gentle-rain",
        "life.springwell", "life.topiary-sentinel", "death.false-epitaph", "death.gravestone-sentinel",
        "balance.three-headed-argument", "balance.dentists-nightmare", "balance.king-of-equal-slices", "death.museum-dinosaur",
        "death.weekend-project", "death.king-of-long-naps", "fire.overheated-genie", "fire.king-of-the-barbecue",
        "fire.borrowed-warmth", "fire.stolen-blanket", "ice.carpet-elephant", "life.lawn-flamingo",
        "life.cactosaurus", "life.king-of-the-garden-party", "life.pocket-nurse", "life.nurse-hippo",
        "myth.bad-hair-day", "myth.staring-contest", "myth.king-of-tall-tales", "myth.opera-high-note",
        "storm.king-of-wet-socks", "storm.magnet-on-a-stick",
        // the cards of 0.7.4
        "life.group-hug", "life.salad-bar-goat", "life.tangled-garden-hose", "life.tip-jar-fairy",
        "ice.sticky-fingered-walrus", "ice.landlord-in-january", "ice.king-of-snow-days", "fire.bucket-of-water",
        "fire.warm-handed-thief", "fire.oven-door", "fire.very-bad-dog", "storm.rubber-boots",
        "storm.battery-breakfast", "myth.plot-hole", "myth.hot-potato", "myth.lint-roller",
        "myth.overbooked-calendar", "death.garlic-bread", "death.cursed-yo-yo", "death.blood-drive",
        "balance.three-sided-coin", "balance.banana-peel", "balance.weather-ban", "balance.library-rules",
        "balance.speeding-ticket",
        // the cards of 0.7.5
        "fire.smoke-machine", "fire.boiling-submarine", "fire.staring-at-the-sun", "fire.grand-finale",
        "ice.coat-check-thief", "ice.foggy-glasses", "ice.brain-freeze", "ice.frozen-shipwreck",
        "ice.coats-for-cocoa", "ice.perfect-snowflake", "storm.thunder-llama", "storm.electric-eel-barber",
        "storm.percussive-repair", "storm.tree-that-fell-on-you", "storm.nothing-up-your-sleeve", "myth.owl-with-opinions",
        "myth.apology-basket", "myth.lighthouse-keepers-cat", "myth.secret-agent-hamsters", "myth.cannonball-yeti",
        "myth.two-headed-movers", "myth.blink-twice", "myth.the-big-twist", "life.scout-trading-post",
        "life.yoga-sloth", "life.friendship-bracelet", "life.buffet-for-everyone", "life.rhino-in-a-flower-crown",
        "life.spicy-starfruit", "death.lost-his-head", "death.vampire-on-a-diet", "death.professional-sigher",
        "death.hearse-in-the-rain", "death.final-notice", "balance.substitute-teacher", "balance.three-small-accountants",
        "balance.polite-buffalo", "balance.sharpened-cat", "balance.jury-duty", "balance.fancy-kitchen-scale",
        "balance.garage-sale", "balance.coupon-exchange", "balance.light-switch-prank", "balance.all-eggs-in-one-basket",
        "balance.one-size-fits-all",
        // the enchants of 0.7.6
        "sun.pinch-of-salt", "sun.reading-glasses", "sun.spoonful-of-mustard", "sun.bigger-glasses", "sun.telescope-hat",
        "sun.bowl-of-chili", "sun.very-pointy-finger", "sun.bucket-of-hot-sauce", "sun.bathtub-of-hot-sauce", "sun.giant-toothpick",
        "sun.honey-on-top", "sun.extra-banana-peel", "sun.kitchen-sharpener", "sun.left-it-in-the-cellar", "sun.sand-to-snow-kit",
        "sun.singing-lessons", "sun.ram-in-the-oven", "sun.crab-recipe", "sun.knights-worst-monday", "sun.balloon-and-a-feather",
        "sun.whole-beehive", "sun.swimming-pool-of-hot-sauce", "sun.fragile-sticker", "sun.super-glue", "sun.brown-paper-bag",
        "sun.very-early-alarm", "sun.five-more-minutes",
        // the minion cards of 0.7.8
        "fire.fired-over-lunch", "storm.borrowed-his-batteries", "myth.bicycle-helmet", "myth.motivational-poster", "myth.unpaid-overtime", "myth.it-was-him-or-me", "myth.duct-tape",
        "myth.sold-for-parts", "myth.swapped-backpacks", "life.moths-in-the-medicine-cabinet", "life.hugged-a-little-too-hard", "death.just-a-little-sip", "balance.team-building-exercise",
        // the last ones, of 0.7.10
        "ice.mountain-with-an-attitude", "life.bear-juggles-pinecones", "death.switch-sides-for-a-cookie", "balance.luxury-tax", "life.spare-life-in-the-drawer",
        "life.soup-that-fixes-everything", "storm.surprise-bear", "fire.meteor-at-midnight", "fire.kebab-chef-on-the-night-shift", "fire.burnt-marshmallow-cannon",
        "ice.yeti-knits-in-the-dark", "ice.who-turned-off-the-sun", "ice.mountain-holds-a-grudge", "storm.river-in-a-worse-mood", "storm.sultan-of-power-cuts",
        "storm.soup-after-dark", "myth.grandma-never-leaves", "myth.snake-found-its-confidence", "myth.viking-horror-night", "life.goat-skipped-breakfast",
        "life.front-desk-is-closed", "life.bear-drops-the-pinecones", "death.vulture-out-of-tissues", "death.genie-reads-page-two", "death.librarian-never-forgets",
        "balance.unfortunate-cookie", "balance.worm-under-the-sandbox", "balance.one-size-fits-nobody",
    };

    internal static bool HitsEveryEnemy(Spell spell) => spell.Mode == TargetMode.AllEnemies || spell.Also.Any(p => p.Mode == TargetMode.AllEnemies) || MinionDoes(spell);

    [Fact]
    public void PvP_bans_only_cards_that_hit_every_enemy()
    {
        var banned = Pack.Spells.Where(s => !s.AllowedInPvP && !s.ItemOnly).ToArray();       // C7: an item card keeps the PvP ban of its card (5 of them), but is no card one brings
        Assert.Equal(34 + 20 + 1 + 16 + 3, banned.Length);      // the last 3: versions that hit everybody
        Assert.All(banned, s => Assert.True(HitsEveryEnemy(s), s.Id));
        Assert.All(AllowedByUs, id => Assert.Equal((true, null), (Pack.Spell(id).AllowedInPvP, Pack.Spell(id).PvPLevel)));
        Assert.Equal(38 + 25 + 45 + 27 + 13 + 28, AllowedByUs.Distinct().Count());
    }

    [Fact]
    public void No_attack_on_every_enemy_gets_into_PvP()
    {
        // Teary Vulture may come: it hurts one enemy and only weakens the others.
        Assert.DoesNotContain(Pack.Spells, s => s.AllowedInPvP && HurtsEveryEnemy(s));
    }

    internal static bool HurtsEveryEnemy(Spell s) =>
        (s.Mode == TargetMode.AllEnemies && Hurts(s.Effects)) || s.Also.Any(p => p.Mode == TargetMode.AllEnemies && Hurts(p.Effects)) || MinionDoes(s);

    /// <summary>The same rule for a hit that a minion brings: Rusty the Statue ends with one.</summary>
    private static bool MinionDoes(Spell s) => s.Summons.SelectMany(m => m.Ways).SelectMany(w => w).SelectMany(t => t.Spells).Any(HurtsEveryEnemy);

    private static bool Hurts(IEnumerable<SpellEffect> effects) => effects.Any(e => e is DamageEffect or DotEffect);
}
