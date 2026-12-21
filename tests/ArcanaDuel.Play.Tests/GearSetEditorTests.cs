using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4, task 6.3: what the gearset page says and shows, without its drawing (the clicks are tested on the pages of both games).</summary>
public sealed class GearSetEditorTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gearseteditor-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    // Real cards (a duel is set up for the numbers), our own pieces.
    private static readonly ContentPack Pack = SampleContent.StarterPack with
    {
        Gear = new[]
        {
            new Gear("hat", "The hat") { Slot = "hat", Level = 50, School = "universal", MaxHealth = 111, HealingOut = 0.1, StunResist = 0.25, ItemCards = new[] { ("fire.greasy-beetle", 2) } },
            new Gear("robe", "The robe") { Slot = "robe", Level = 50, School = "universal", MaxHealth = 9, HealingOut = 0.05, HealingIn = 0.2, ItemCards = new[] { ("fire.greasy-beetle", 1) } },
            new Gear("boots", "The boots") { Slot = "boots", Level = 60, School = "universal", MaxHealth = 1000 },
        },
    };

    private GearSetEditor Editor(int level, params GearSet[] sets)
    {
        var store = new PlayerStore(_folder);
        var player = store.Found(store.SignIn("Tester", out _)!, Pack.Gear.Select(g => g.Id), out _);
        foreach (var set in sets) player = store.SaveGearSet(player, set, out _);
        return new GearSetEditor(store, player, Pack, "fire", level);
    }

    private static GearSet Set(int level, params string[] ids) => new("fire", level, ids.ToDictionary(id => id));       // a piece here is called as its slot

    [Theory]
    [InlineData(50, 50)]
    [InlineData(57, 50)]
    [InlineData(180, 180)]
    [InlineData(3, 10)]
    public void It_opens_the_set_of_the_ten_the_player_duels_at(int duels, int opened) => Assert.Equal(opened, Editor(duels).Level);

    [Fact]
    public void The_numbers_are_those_of_a_duel_of_the_open_level_in_what_is_worn_there()
    {
        var editor = Editor(50, Set(50, "hat", "robe"));
        int own = WizardLevels.Exact("fire", 50).Health;
        Assert.Equal(own + 120, editor.Stats.MaxHealth);
        Assert.Equal(0.25, editor.Stats.StunResist);
        Assert.Equal("Level 50 Fire wizard in this set", editor.StatsWords);
        Assert.Equal(new[] { "Also: stun resist 25%, archmastery 40, healing given +15%, healing received +20%.", $"Item cards in your deck: {Pack.Spell("fire.greasy-beetle").FullName} x3." }, editor.MoreStats(editor.Stats));

        editor.Level = 100;                                                                   // empty: the set of level 50 is worn, by a wizard of level 100
        Assert.Equal(WizardLevels.Exact("fire", 100).Health + 120, editor.Stats.MaxHealth);
        Assert.Equal("Level 100 Fire wizard in your level 50 set", editor.StatsWords);

        editor.Level = 40;
        Assert.Equal(WizardLevels.Exact("fire", 40).Health, editor.Stats.MaxHealth);
        Assert.Equal("Level 40 Fire wizard without gear", editor.StatsWords);
        Assert.Empty(editor.MoreStats(editor.Stats));
    }

    [Fact]
    public void The_words_name_the_duels_a_set_is_worn_in_up_to_the_next_set()
    {
        var editor = Editor(50, Set(50, "hat"), Set(70, "hat"), Set(80, "hat"));
        Assert.StartsWith("Duels of level 50 to 60 wear this set.", editor.Words);
        editor.Level = 70;
        Assert.StartsWith("Level 70 duels wear this set.", editor.Words);
        editor.Level = 80;
        Assert.StartsWith("Duels of level 80 to 180 wear this set.", editor.Words);
        editor.Level = 60;
        Assert.Equal("This set is empty: a level 60 duel wears your level 50 set.", editor.Words);
    }

    [Fact]
    public void A_piece_that_does_not_fit_its_set_any_more_or_is_gone_says_why_a_duel_does_not_wear_it()
    {
        var store = new PlayerStore(_folder);
        var player = store.Found(store.SignIn("Tester", out _)!, new[] { "hat", "boots", "gone" }, out _);
        player = store.SaveGearSet(player, new GearSet("fire", 50, new Dictionary<string, string> { ["hat"] = "hat", ["boots"] = "boots", ["ring"] = "gone" }), out _);
        var slots = new GearSetEditor(store, player, Pack, "fire", 50).Slots.ToDictionary(s => s.Slot);
        Assert.Equal(("The hat", null), (slots["hat"].Words, slots["hat"].WhyNot));
        Assert.Equal(("The boots", "The boots is level 60. This gearset is for level 50."), (slots["boots"].Words, slots["boots"].WhyNot));
        Assert.Equal(("a piece the game does not have now", "The game does not have this piece now."), (slots["ring"].Words, slots["ring"].WhyNot));
        Assert.Equal(("nothing", null), (slots["robe"].Words, slots["robe"].WhyNot));
    }
}
