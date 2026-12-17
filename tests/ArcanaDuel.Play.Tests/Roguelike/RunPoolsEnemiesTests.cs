using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [P3.1] The pool file's OPTIONAL <c>enemies</c> section: per-character health, level band and deck edits merged into the run pack by <see cref="RunPools.Apply"/>. Every case is built
/// over the REAL shipped pack (<see cref="SampleContent.StarterPack"/>), whose first enemy is <c>rogue.wandering-dust-bunny</c> (55 health, band 1 to 3, deck of 6 death cards x2).
/// The load-bearing control is the first test: a file WITHOUT the section changes nothing, so every existing run (and the built-in default pool file) is byte-for-byte as before.
/// </summary>
public class RunPoolsEnemiesTests
{
    private const string Bunny = "rogue.wandering-dust-bunny";
    private const string Scout = "rogue.candlewick-scout";

    // A FRESH instance per test (same characters and spells as the shipped pack). RunPools.Apply records the pools against the pack it returns, and returns the very same instance when
    // there is nothing to merge, so applying to the shared SampleContent.StarterPack would attach pools to it and break every test that expects RunPools.Of(StarterPack) to be null.
    private static ContentPack NewBase() => SampleContent.StarterPack with { };

    // A pool file whose only content is the given "enemies" JSON object text (null = no section at all).
    private static string PoolFile(string? enemies) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,"
        + "\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}"
        + (enemies is null ? "" : ",\"enemies\":" + enemies) + "}";

    private static ContentPack Applied(ContentPack basePack, string? enemies) => RunPools.Apply(basePack, RunPools.Parse(PoolFile(enemies))!);

    private static CharacterDef Char(ContentPack pack, string id) => pack.Characters.Single(c => c.Id == id);

    private static string Cards(Deck d) => string.Join(",", d.Cards.Select(c => $"{c.SpellId}x{c.Copies}"));

    // ---------------- (pin) no section: nothing changes ----------------

    [Fact]
    public void NoEnemiesSection_RunPackIsTheBasePack_EveryEnemyUnchanged()
    {
        var basePack = NewBase();
        var run = Applied(basePack, null);
        Assert.Same(basePack, run);                       // the early return: not even a new pack instance

        var def = Char(run, Bunny);
        Assert.Equal(55, def.Build.BaseMaxHealth);    // hand-checked against content/starter-pack.json: the 55 HP first enemy
        Assert.Equal("death.grave-edgex2,death.ill-omenx2,death.mortal-snarex2,death.gloom-prickx2,death.restless-platex2,death.shroud-veilx2", Cards(def.Build.Deck!));
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 435, 1, 3), def.Roguelike);

        // An EMPTY enemies object and a section of only unusable entries are the same as no section.
        Assert.Same(basePack, Applied(basePack, "{}"));
        Assert.Same(basePack, Applied(basePack, "[1,2]"));
        Assert.Same(basePack, Applied(basePack, "{\"" + Bunny + "\":5}"));
    }

    // ---------------- edited enemy: health + deck ----------------

    [Fact]
    public void EditedEnemy_HealthAndDeck_ShowInTheRunPackAndInTheSeatedCombatant()
    {
        const string edit = "{\"" + Bunny + "\":{\"health\":999,\"deck\":[{\"spell\":\"death.ill-omen\",\"copies\":3},{\"spell\":\"death.grave-edge\",\"copies\":1}]}}";
        var basePack = NewBase();
        var run = Applied(basePack, edit);
        var def = Char(run, Bunny);

        Assert.Equal(999, def.Build.BaseMaxHealth);
        Assert.Equal("death.ill-omenx3,death.grave-edgex1", Cards(def.Build.Deck!));
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 435, 1, 3), def.Roguelike);   // band untouched when not edited
        Assert.Equal("deck.rogue.wandering-dust-bunny", def.Build.Deck!.Id);                    // the rest of the deck record (id, limits) is kept
        Assert.Equal(60, def.Build.Deck!.MaxCards);

        // Seat it: the live combatant carries the edit, the unedited base enemy does not (control).
        var before = Char(basePack, Bunny).Build.Build();
        var seated = def.Build.Build();
        Assert.Equal(55, before.MaxHealth);
        Assert.Equal(999, seated.MaxHealth);
        Assert.Equal(999, seated.Health);
        Assert.Equal("death.ill-omenx3,death.grave-edgex1", Cards(seated.Deck!));
        Assert.Equal(6, before.Deck!.Cards.Count);

        // Everybody else is the same character as in the base pack, and the base pack itself is not changed.
        Assert.Same(Char(basePack, Scout), Char(run, Scout));
        Assert.Equal(55, Char(basePack, Bunny).Build.BaseMaxHealth);
        Assert.Equal(basePack.Characters.Count, run.Characters.Count);
        Assert.Equal(basePack.Characters.Select(c => c.Id), run.Characters.Select(c => c.Id));
        Assert.Same(basePack.Spells, run.Spells);
    }

    // ---------------- band ----------------

    [Fact]
    public void EditedBand_ShowsOnRoguelikeInfo_AndDrivesWhichEnemyIsPicked()
    {
        var basePack = NewBase();
        var run = Applied(basePack, "{\"" + Bunny + "\":{\"bandFrom\":40,\"bandTo\":45}}");
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 435, 40, 45), Char(run, Bunny).Roguelike);
        Assert.Equal(55, Char(run, Bunny).Build.BaseMaxHealth);   // only the band changed
        Assert.Equal(6, Char(run, Bunny).Build.Deck!.Cards.Count);

        // At map level 42, roll 0 takes the first character of the tier in card-file order. Base: the Pebble Pirate (band 38 to 44) is first. Edited: the Dust Bunny is
        // in band and earlier in the card file, so it is picked. This is the same RunEnemies.Pick a run uses, so a band edit really moves where the enemy turns up.
        Assert.Equal("rogue.pebble-pirate", RunEnemies.Pick(basePack, 1, 42, RoguelikeKind.Regular, 0.0, Array.Empty<string>()));
        Assert.Equal(Bunny, RunEnemies.Pick(run, 1, 42, RoguelikeKind.Regular, 0.0, Array.Empty<string>()));
    }

    // ---------------- bad entries ----------------

    [Fact]
    public void BadEntries_AreIgnoredSafely_NeverThrow()
    {
        // Each bad entry sits on its OWN character so one cannot hide another.
        string edits = "{"
            + "\"rogue.no-such-enemy\":{\"health\":5000,\"bandFrom\":1,\"bandTo\":2,\"deck\":[{\"spell\":\"death.ill-omen\",\"copies\":1}]},"      // unknown id: whole entry ignored
            + "\"" + Bunny + "\":{\"health\":-40,\"bandFrom\":9,\"bandTo\":2,"                                                                     // negative health + inverted band: both kept as before
            + "\"deck\":[{\"spell\":\"death.ill-omen\",\"copies\":2},{\"spell\":\"no.such.spell\",\"copies\":4},{\"spell\":\"death.grave-edge\",\"copies\":1}]},"   // unknown spell: that card only dropped
            + "\"" + Scout + "\":{\"health\":\"lots\",\"bandFrom\":7,"                                                                             // non-int health; half a band (no bandTo): both kept
            + "\"deck\":[{\"spell\":\"no.such.spell\",\"copies\":2},{\"spell\":\"also.none\",\"copies\":1}]},"                                    // every card unknown: original deck kept
            + "\"rogue.one-eyed-hall-monitor\":{\"health\":0,\"deck\":[]},"                                                                         // zero health, empty deck: both kept
            + "\"rogue.gravel-sphinx-intern\":{\"health\":12.5,\"deck\":[{\"spell\":\"death.ill-omen\",\"copies\":0}]},"                            // fractional health, zero copies: both kept
            + "\"rogue.thundercloud-doorman\":\"just a string\""                                                                                   // not an object
            + "}";
        var basePack = NewBase();
        ContentPack run = null!;
        var ex = Record.Exception(() => run = Applied(basePack, edits));
        Assert.Null(ex);

        Assert.DoesNotContain(run.Characters, c => c.Id == "rogue.no-such-enemy");
        Assert.Equal(basePack.Characters.Count, run.Characters.Count);

        var bunny = Char(run, Bunny);
        Assert.Equal(55, bunny.Build.BaseMaxHealth);                                             // negative health ignored
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 435, 1, 3), bunny.Roguelike);   // inverted band ignored
        Assert.Equal("death.ill-omenx2,death.grave-edgex1", Cards(bunny.Build.Deck!));           // unknown spell dropped, the rest kept in order

        var scout = Char(run, Scout);
        Assert.Equal(150, scout.Build.BaseMaxHealth);
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 2545, 4, 8), scout.Roguelike);
        Assert.Same(Char(basePack, Scout).Build.Deck, scout.Build.Deck);                             // all-unknown deck: the original deck, untouched

        foreach (var id in new[] { "rogue.one-eyed-hall-monitor", "rogue.gravel-sphinx-intern", "rogue.thundercloud-doorman" })
            Assert.Equal(Char(basePack, id), Char(run, id));                                         // value-equal (records) to the base character
        Assert.Same(Char(basePack, "rogue.gravel-sphinx-intern").Build.Deck, Char(run, "rogue.gravel-sphinx-intern").Build.Deck);
    }

    // ---------------- online equivalence (the hash gate) ----------------

    [Fact]
    public void Online_SameBytesGiveBothComputersTheSameEditedEnemy_AndTheSameHash()
    {
        const string edit = "{\"" + Bunny + "\":{\"health\":999,\"bandFrom\":3,\"bandTo\":6,\"deck\":[{\"spell\":\"death.ill-omen\",\"copies\":3},{\"spell\":\"death.grave-edge\",\"copies\":1}]}}";
        byte[] bytes = Encoding.UTF8.GetBytes(PoolFile(edit));

        var host = RunPools.FromBytes(bytes);    // the host builds its run pack from its own bytes ...
        var guest = RunPools.FromBytes(bytes);   // ... the guest from the bytes that came over the wire: the same
        Assert.NotNull(host);
        Assert.NotNull(guest);
        Assert.Equal(host!.Value.Hash, guest!.Value.Hash);

        var h = Char(host.Value.RunPack, Bunny);
        var g = Char(guest.Value.RunPack, Bunny);
        Assert.Equal(999, h.Build.BaseMaxHealth);
        Assert.Equal(h.Build.BaseMaxHealth, g.Build.BaseMaxHealth);
        Assert.Equal(Cards(h.Build.Deck!), Cards(g.Build.Deck!));
        Assert.Equal("death.ill-omenx3,death.grave-edgex1", Cards(g.Build.Deck!));
        Assert.Equal(h.Roguelike, g.Roguelike);
        Assert.Equal(new RoguelikeInfo(RoguelikeKind.Regular, 1, 435, 3, 6), g.Roguelike);
        Assert.Equal(h.Build.Build().MaxHealth, g.Build.Build().MaxHealth);                       // both would seat the same enemy

        // The whole character list agrees, not just the edited one (host and guest cannot diverge on any enemy).
        Assert.Equal(
            host.Value.RunPack.Characters.Select(c => $"{c.Id}|{c.Build.BaseMaxHealth}|{(c.Build.Deck is null ? "" : Cards(c.Build.Deck))}|{c.Roguelike}"),
            guest.Value.RunPack.Characters.Select(c => $"{c.Id}|{c.Build.BaseMaxHealth}|{(c.Build.Deck is null ? "" : Cards(c.Build.Deck))}|{c.Roguelike}"));

        // CONTROL: the same file WITHOUT the edit hashes differently and leaves the 55 HP enemy as shipped, so the gate really does tell the two runs apart.
        var plain = RunPools.FromBytes(Encoding.UTF8.GetBytes(PoolFile(null)));
        Assert.NotNull(plain);
        Assert.NotEqual(host.Value.Hash, plain!.Value.Hash);
        Assert.Equal(55, Char(plain.Value.RunPack, Bunny).Build.BaseMaxHealth);
    }

    // ---------------- the built-in default pool file stays enemy-edit free ----------------

    [Fact]
    public void BuiltInDefaultPoolFile_HasNoEnemyEdits_SoTheDefaultRunPackIsUnchanged()
    {
        var made = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes);
        Assert.NotNull(made);
        Assert.Empty(RunPools.Of(made!.Value.RunPack)!.EnemyEdits);
        Assert.Equal(55, Char(made.Value.RunPack, Bunny).Build.BaseMaxHealth);
        Assert.Equal(6, Char(made.Value.RunPack, Bunny).Build.Deck!.Cards.Count);
    }
}
