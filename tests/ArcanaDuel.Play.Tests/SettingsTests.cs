using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "arcana-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string File_ => Path.Combine(_dir, Settings.FileName);

    private void Write(string text)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, text);
    }

    [Fact]
    public void Every_wizard_keeps_a_monster_deck_of_its_own()
    {
        // User, 2026-12-30: "i'm gonna have it saved to each wizard so you can have like a setup on each wizard".
        var (fire, ice, open) = (ArcanaDuel.Play.Lanes.LaneDeck.Starter("fire"), ArcanaDuel.Play.Lanes.LaneDeck.Starter("ice") with { Monsters = ["rogue.the-moon-hamster"] }, ArcanaDuel.Play.Lanes.LaneDeck.Starter("ice") with { Guards = [] });
        var kept = new Settings().WithLaneDeck(ice, false).WithLaneDeck(fire, false).WithLaneDeck(open, true);
        Assert.True(kept.Save(_dir));
        foreach (var s in new[] { kept, Settings.Load(_dir) })
        {
            Assert.Equal("fire", s.LaneDeck!.School);                                          // the one that was played last
            Assert.Equal(["fire", "ice"], s.LaneDecksOf(false).Keys.Order());
            Assert.Equal(["rogue.the-moon-hamster"], s.LaneDecksOf(false)["ice"].Monsters);
            Assert.Equal(3, s.LaneDecksOf(false)["ice"].Guards.Count);
            Assert.Empty(s.LaneDecksOf(true)["ice"].Guards);                                    // the ones made with everything unlocked stay apart
        }
        // A file from before has one deck: it belongs to its wizard.
        var old = Settings.Parse("{\"lanes\": {\"school\": \"storm\", \"guards\": [], \"monsters\": [\"a\"]}}");
        Assert.Equal(["a"], old.LaneDecksOf(false)["storm"].Monsters);
        Assert.Empty(old.LaneDecksOf(true));
        Assert.Empty(Settings.Parse("{\"lanesOf\": [1, 2]}").LaneDecksOf(false));
        Assert.Empty(Settings.Parse("{\"lanesOf\": {\"fire\": 5}}").LaneDecksOf(false));
    }

    private static void AssertDefaults(Settings s)
    {
        var d = new Settings();
        Assert.Equal(PlaySpeed.Normal, s.Speed);
        Assert.Equal(1280, s.WindowWidth);
        Assert.Equal(720, s.WindowHeight);
        Assert.Equal((0.8, 0.5), (s.Volume, s.MusicVolume));
        Assert.Equal(d.LastChoices, s.LastChoices);
        Assert.Equal(1, s.LastChoices.SideSize);
        Assert.Null(s.LastChoices.PlayerSchool);
        Assert.Null(s.LastChoices.Seed);
    }

    [Fact]
    public void A_missing_folder_or_file_gives_defaults()
    {
        AssertDefaults(Settings.Load(Path.Combine(_dir, "nope", "nowhere")));
        Directory.CreateDirectory(_dir);
        AssertDefaults(Settings.Load(_dir));
    }

    [Fact]
    public void Save_then_load_gives_the_same_settings()
    {
        var s = new Settings
        {
            Speed = PlaySpeed.Fast,
            WindowWidth = 1920,
            WindowHeight = 1080,
            Volume = 0.25, MusicVolume = 0.8,
            LastPlayer = "RoosterCat",
            LastAddress = "25.1.2.3", NewLook = true,
            LastChoices = new DuelChoices
            {
                PlayerSchool = "storm", OpponentSchool = null, Format = DuelFormat.PvPAlternating, SideSize = 3, Seed = 42, Difficulty = Difficulty.Easy, Level = 120,
            },
        };
        Assert.True(s.Save(_dir));          // makes the folder
        var back = Settings.Load(_dir);
        Assert.Equal(s.TournamentSchools, back.TournamentSchools);
        Assert.Equal(s, back with { TournamentSchools = s.TournamentSchools });     // a record compares lists by reference
        Assert.Equal(PlaySpeed.Fast, back.Speed);
        Assert.Equal("storm", back.LastChoices.PlayerSchool);
        Assert.Null(back.LastChoices.OpponentSchool);
        Assert.Equal(DuelFormat.PvPAlternating, back.LastChoices.Format);
        Assert.Equal(42, back.LastChoices.Seed);
        Assert.Equal(120, back.LastChoices.Level);
        Assert.Equal(Difficulty.Easy, back.LastChoices.Difficulty);
        Assert.False(File.Exists(File_ + ".tmp"));
    }

    [Fact]
    public void The_file_is_readable_json_with_names_not_numbers()
    {
        new Settings { Speed = PlaySpeed.Instant }.Save(_dir);
        string text = File.ReadAllText(File_);
        Assert.Contains("\"speed\": \"Instant\"", text);
        Assert.Contains("\"format\": \"PvE\"", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    [InlineData("\"hello\"")]
    [InlineData("{\"speed\": 7, \"windowWidth\": \"wide\", \"volume\": [], \"lastChoices\": 5}")]
    public void A_broken_file_gives_defaults_and_never_throws(string text)
    {
        Write(text);
        AssertDefaults(Settings.Load(_dir));
    }

    [Fact]
    public void Control_a_good_file_is_not_thrown_away()
    {
        // If Load always returned defaults the broken-file tests above would prove nothing.
        Write("{\"speed\":\"fast\",\"windowWidth\":1600,\"windowHeight\":900,\"volume\":0.5}");
        var s = Settings.Load(_dir);
        Assert.Equal(PlaySpeed.Fast, s.Speed);
        Assert.Equal(1600, s.WindowWidth);
        Assert.Equal(900, s.WindowHeight);
        Assert.Equal(0.5, s.Volume);
    }

    [Fact]
    public void One_bad_field_defaults_only_that_field()
    {
        Write("{\"speed\":\"warp\",\"windowWidth\":1600,\"windowHeight\":900,\"volume\":3,"
            + "\"lastChoices\":{\"playerSchool\":\"ice\",\"sideSize\":9,\"format\":\"PvPAlternating\",\"seed\":\"x\",\"easyOpponent\":true}}");
        var s = Settings.Load(_dir);
        Assert.Equal(PlaySpeed.Normal, s.Speed);            // unknown speed
        Assert.Equal(1600, s.WindowWidth);                   // good
        Assert.Equal(0.8, s.Volume);                         // out of range
        Assert.Equal("ice", s.LastChoices.PlayerSchool);     // good
        Assert.Equal(1, s.LastChoices.SideSize);             // 9 is not 1 to 4
        Assert.Equal(DuelFormat.PvPAlternating, s.LastChoices.Format);
        Assert.Null(s.LastChoices.Seed);                     // a string is not a seed
        Assert.Equal(Difficulty.Easy, s.LastChoices.Difficulty);     // the older easyOpponent flag is still read
    }

    private Settings LoadChoices(string lastChoices)
    {
        Write("{\"lastChoices\":{" + lastChoices + "}}");
        return Settings.Load(_dir);
    }

    [Fact]
    public void An_older_easyOpponent_flag_loads_as_Easy_or_Medium_and_a_missing_one_as_Medium()
    {
        Assert.Equal(Difficulty.Easy, LoadChoices("\"easyOpponent\":true").LastChoices.Difficulty);
        Assert.Equal(Difficulty.Medium, LoadChoices("\"easyOpponent\":false").LastChoices.Difficulty);
        Assert.Equal(Difficulty.Medium, LoadChoices("\"sideSize\":2").LastChoices.Difficulty);                 // neither key: never Easy by accident (default(Difficulty) is Easy)
        Assert.Equal(Difficulty.Medium, Settings.Load(Path.Combine(_dir, "nothing-here")).LastChoices.Difficulty);   // no file at all
        Assert.Equal(Difficulty.Medium, new Settings().LastChoices.Difficulty);
        Assert.Equal(Difficulty.Medium, new DuelChoices().Difficulty);
    }

    [Fact]
    public void The_difficulty_name_wins_over_the_older_flag_and_a_bad_one_never_throws()
    {
        Assert.Equal(Difficulty.Hard, LoadChoices("\"difficulty\":\"Hard\"").LastChoices.Difficulty);
        Assert.Equal(Difficulty.Easy, LoadChoices("\"difficulty\":\"easy\"").LastChoices.Difficulty);              // case does not matter
        Assert.Equal(Difficulty.Hard, LoadChoices("\"difficulty\":\"Hard\",\"easyOpponent\":true").LastChoices.Difficulty);
        Assert.Equal(Difficulty.Easy, LoadChoices("\"difficulty\":\"Nightmare\",\"easyOpponent\":true").LastChoices.Difficulty);   // unknown name: falls back to the older flag
        Assert.Equal(Difficulty.Medium, LoadChoices("\"difficulty\":\"Nightmare\"").LastChoices.Difficulty);       // unknown name, no flag: Medium
        Assert.Equal(Difficulty.Medium, LoadChoices("\"difficulty\":7").LastChoices.Difficulty);                     // a number is not a name
        Assert.Equal(Difficulty.Medium, LoadChoices("\"difficulty\":\"1\"").LastChoices.Difficulty);                // nor is a numeric string
        Assert.Equal(Difficulty.Medium, LoadChoices("\"difficulty\":null").LastChoices.Difficulty);
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    [InlineData(Difficulty.Hard)]
    public void The_difficulty_is_saved_as_its_name_and_comes_back(Difficulty difficulty)
    {
        var s = new Settings { LastChoices = new DuelChoices { Difficulty = difficulty } };
        Assert.True(s.Save(_dir));
        string text = File.ReadAllText(File_);
        Assert.Contains($"\"difficulty\": \"{difficulty}\"", text);        // a string, not a number
        Assert.DoesNotContain("easyOpponent", text);                         // the older key is read, never written
        Assert.Equal(difficulty, Settings.Load(_dir).LastChoices.Difficulty);
    }

    [Fact]
    public void Window_size_must_be_sensible_and_both_numbers_good()
    {
        Write("{\"windowWidth\":100,\"windowHeight\":900}");
        var tiny = Settings.Load(_dir);
        Assert.Equal(1280, tiny.WindowWidth);
        Assert.Equal(720, tiny.WindowHeight);   // the pair is dropped together, so the shape never half-changes

        Write("{\"windowWidth\":1600}");
        Assert.Equal(1280, Settings.Load(_dir).WindowWidth);

        Write("{\"windowWidth\":99999,\"windowHeight\":99999}");
        Assert.Equal(1280, Settings.Load(_dir).WindowWidth);
    }

    [Fact]
    public void A_number_is_not_accepted_for_an_enum()
    {
        Write("{\"speed\":2,\"lastChoices\":{\"format\":1}}");
        var s = Settings.Load(_dir);
        Assert.Equal(PlaySpeed.Normal, s.Speed);
        Assert.Equal(DuelFormat.PvE, s.LastChoices.Format);
        Write("{\"speed\":\"2\",\"lastChoices\":{\"format\":\"7\"}}");
        s = Settings.Load(_dir);
        Assert.Equal(PlaySpeed.Normal, s.Speed);
        Assert.Equal(DuelFormat.PvE, s.LastChoices.Format);
    }

    [Fact]
    public void Save_into_an_impossible_place_returns_false_and_never_throws()
    {
        Directory.CreateDirectory(_dir);
        string blocker = Path.Combine(_dir, "afile");
        File.WriteAllText(blocker, "x");
        Assert.False(new Settings().Save(Path.Combine(blocker, "sub")));   // a folder cannot be made under a file
    }

    [Fact]
    public void A_failed_save_leaves_the_old_file_alone()
    {
        new Settings { Speed = PlaySpeed.Fast }.Save(_dir);
        Assert.False(new Settings { Volume = double.NaN }.Save(_dir));     // NaN cannot be written as json
        Assert.Equal(PlaySpeed.Fast, Settings.Load(_dir).Speed);
    }

    [Fact]
    public void The_last_tournament_is_kept_and_nonsense_in_it_is_left_out()
    {
        new Settings { TournamentSize = 4, TournamentRules = new TournamentRules(3, true), TournamentSchools = new[] { "fire", null, "ice" } }.Save(_dir);
        var s = Settings.Load(_dir);
        Assert.Equal((4, new TournamentRules(3, true)), (s.TournamentSize, s.TournamentRules));
        Assert.Equal(new[] { "fire", null, "ice" }, s.TournamentSchools);

        Write("{\"tournament\":{\"size\":40,\"lives\":2,\"schools\":[\"cheese\",7,\"storm\",\"ice\"]}}");
        s = Settings.Load(_dir);
        Assert.Equal((8, new TournamentRules()), (s.TournamentSize, s.TournamentRules));
        Assert.Equal(new[] { null, null, "storm" }, s.TournamentSchools);
    }

    [Fact]
    public void The_draft_done_warning_flag_round_trips_and_defaults_to_showing()
    {
        Assert.True(new Settings().WarnOnDraftDone);                                     // item 7a/BA: show it until the player turns it off
        Assert.False(Settings.Parse(new Settings { WarnOnDraftDone = false }.ToJson()).WarnOnDraftDone);
        Assert.True(Settings.Parse(new Settings { WarnOnDraftDone = true }.ToJson()).WarnOnDraftDone);
        Assert.True(Settings.Parse("{}").WarnOnDraftDone);                              // an older file without the field keeps the warning
    }

    [Fact]
    public void The_battle_report_flag_round_trips_and_defaults_to_on()
    {
        Assert.True(new GameRules().ShowBattleReport);                                  // item 10a/BE: the report shows unless turned off
        var off = Settings.Parse(new Settings { Rules = new GameRules { ShowBattleReport = false } }.ToJson());
        Assert.False(off.Rules.ShowBattleReport);                                       // control: drop the Parse arm and this reads true again
        Assert.True(Settings.Parse(new Settings { Rules = new GameRules { ShowBattleReport = true } }.ToJson()).Rules.ShowBattleReport);
        Assert.True(Settings.Parse("{\"rules\":{}}").Rules.ShowBattleReport);           // an older file without the field keeps the report on
    }
}
