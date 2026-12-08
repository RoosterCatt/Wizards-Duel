using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// PINNED reference for the 18 legacy sample spells (original ids kept). Phase 0/1 held the old invented
/// numbers; W2 Phase C replaced them with W101-sourced values, typed here BY HAND from
/// <c>docs/card-sources.md</c> (not pasted from engine output). The parity tests prove the JSON-loaded pack
/// still matches this file exactly. Do not "fix" or retune it casually: if the JSON pack ever diverges from
/// this file, the parity test must fail, and the change must be logged in card-sources.
/// 2026-12-03 (borrowed-number swap, <c>docs/borrowed-card-swap.md</c>): ten of the 18 slots now hold the right school's
/// spell (new ids for six of them); they are typed here BY HAND from that table, and the moves are logged in
/// <c>docs/card-swap-golden-changes.md</c>.
/// </summary>
internal static class LegacyStarterPack
{
    private const string Fire = "fire";
    private const string Ice = "ice";
    private const string Storm = "storm";

    public static ContentPack Build()
    {
        var schools = new List<School>
        {
            new(Fire, "Fire"),
            new(Ice, "Ice"),
            new(Storm, "Storm"),
        };

        var spells = new List<Spell>
        {
            new("fire.cinder-strike", "Cinder Strike", Fire, 3, 0.75, new DamageEffect(295, 355)),
            new("fire.triple-tinder", "Triple Tinder", Fire, 2, 1.00, TargetMode.SingleEnemy,
                new SpellEffect[] { new TrapEffect(0.40, new[] { "fire" }), new TrapEffect(0.40, new[] { "fire" }), new TrapEffect(0.40, new[] { "fire" }) }),
            new("fire.spark",         "Flint Flick",   Fire, 1, 0.75, new DamageEffect(80, 120)),

            new("ice.tidewall",       "Tidewall",      Ice,  1, 1.00, TargetMode.AllAllies,
                new SpellEffect[] { new ShieldEffect(0.45) }),
            new("ice.rimeball-lob",   "Rimeball Lob",  Ice,  3, 0.80, new DamageEffect(240, 300)),

            new("storm.cutting-wind",   "Cutting Wind",  Storm,  2, 0.70, new DamageEffect(245, 285)),

            new("fire.smolder",        "Smolder",        Fire, 5, 0.75, TargetMode.AllEnemies,
                new SpellEffect[] { new DotEffect(PerTick: 175, Ticks: 3) }),
            new("fire.wildfire-sweep", "Wildfire Sweep", Fire, 4, 0.75, TargetMode.AllEnemies,
                new SpellEffect[] { new DamageEffect(305, 345) }),
            new("fire.scorch-lance",   "Scorch Lance",   Fire, 2, 0.75, TargetMode.SingleEnemy,
                new SpellEffect[] { new DamageEffect(100), new DotEffect(PerTick: 70, Ticks: 3) }),
            new("fire.ember-plume",    "Ember Plume",    Fire, 5, 0.75, new DamageEffect(515, 595)),

            new("ice.whiteout-squall", "Whiteout Squall", Ice, 4, 0.80, TargetMode.AllEnemies,
                new SpellEffect[] { new DamageEffect(250, 290) }),
            new("ice.restoring-veil",  "Restoring Veil",  Ice, 0, 1.00, TargetMode.SelfOrAlly,
                new SpellEffect[] { new ShieldEffect(0.70, new[] { "fire" }), new ShieldEffect(0.70, new[] { "storm" }) }),
            new("ice.sapping-mist",    "Sapping Mist",    Ice, 0, 1.00, TargetMode.SingleEnemy,
                new SpellEffect[] { new WeaknessEffect(0.35, new[] { "ice" }) }),

            new("storm.snare-gust",      "Snare Gust",      Storm, 0, 1.00, TargetMode.SingleEnemy,
                new SpellEffect[] { new TrapEffect(0.40, new[] { "storm" }) }),
            new("storm.sever-charm",     "Sever Charm",     Storm, 8, 0.70, TargetMode.SingleEnemy,
                new SpellEffect[] { new DamageEffect(975), new DispelEffect(DispelKind.Charm), new DispelEffect(DispelKind.Charm) }),
            new("storm.loosened-grip",   "Loosened Grip",   Storm, 0, 1.00, new DispelEffect(DispelKind.Charm)),
            new("storm.thunderhead-verdict", "Thunderhead Verdict", Storm, 7, 0.70, TargetMode.AllEnemies,
                new SpellEffect[] { new DamageEffect(690), new StunEffect() }),
            new("storm.charged-front",   "Charged Front",   Storm, 1, 1.00, TargetMode.AllEnemies,
                new SpellEffect[] { new TrapEffect(0.25, new[] { "storm" }) }),
        };

        return new ContentPack("starter", "Starter Pack", ContentPack.OriginalAuthored, schools, spells);
    }
}
