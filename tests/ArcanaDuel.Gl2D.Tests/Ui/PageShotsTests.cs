using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Round 4b: <c>--shot</c> draws the pages around the duel (<see cref="PageShots"/>), with the names of the WPF ones. Every page is drawn at 1280x720 through the real pages over a
/// made-up player and real lobbies on this computer, must come out drawn (not the empty felt), and the same twice (fixed addresses, seeded player, fixed days).
/// </summary>
public sealed class PageShotsTests : IClassFixture<PageShotsTests.WarmUp>
{
    /// <summary>The throw-away render comes before the first test, not in it: with both in one test it took over 4 minutes on a busy computer, and 5 is a hang (tests/hang.runsettings).</summary>
    public sealed class WarmUp { public WarmUp() => _ = Warm.Value; }

    private const int W = 1280, H = 720;

    /// <summary>The pages the WPF <c>Shots.Pages</c> and <c>TournamentPages</c> make, by their names: each one must be in ours so the pictures pair up.</summary>
    private static readonly string[] WpfNames =
    {
        "title", "schools", "rules", "computers", "start-screen", "sign-in", "stats", "stats-empty", "decks", "decks-ready-made", "deck-editor", "deck-editor-versions",
        "fusing-versions", "cards", "cards-signs", "others", "others-problem", "lobby-host", "lobby-host-no-hamachi", "lobby-guest",
        "tournament-one-life", "tournament-three-lives", "tournament-random", "tournament-host", "tournament-guest", "tournament-drawn", "tournament-round", "tournament-over", "end-lobby",
    };

    /// <summary>The states made for the four fixes of 2026-12-06 (draft "Create deck", a boss lobby, the lobby's "All cards" board, a minion's spells in the deck editor).</summary>
    private static readonly string[] NewStates = { "draft-create-deck", "lobby-boss", "lobby-all-cards", "deck-editor-minion-spells", "settings", "settings-sandbox",       // the settings over any page (user, 2026-12-29)
        "rules-read-only", "rules-stats-read-only", "boss-page", "boss-list-modes", "modes-solo", "modes-lobby16", "modes-roguelike-solo", "modes-roguelike-saved", "lobby-boss-list", "lobby-boss-computer-editor", "lobby-computers", "lobby-computer-editor", "tournament-draft-ready", "tournament-draft-opened", "draft-done-are-you-sure", "draft-deck-locked",
        "gearsets", "gearsets-high", "gearsets-lower", "gearsets-no-set", "gearsets-nothing-found", "gearsets-every", "gearsets-every-filled",       // 0.8.4.4, task 6.3
        "run-start", "run-start-new-player", "run-start-upgrades", "run-start-gear", "run-map-start", "run-map", "run-map-mid", "run-map-boss",
        // 0.8.4.3 E5 (U34): the page count went 88 -> 89 solely for the one new page, "run-map-backpack-stats" (the backpack Stats tab).
        "run-map-backpack-gear-empty", "run-map-backpack-gear", "run-map-backpack-gear-hat", "run-gear-figures", "run-gear-kinds", "run-gear-compare", "run-deck-editor-gear", "run-map-backpack-stats", "run-map-backpack-deck", "run-map-backpack-deck-empty", "run-map-backpack-settings", "run-map-backpack-save",
        "run-event-bazaar", "run-event-campfire", "run-event-chest", "run-event-bazaar-gear", "run-event-bazaar-cards", "run-event-bazaar-potions", "run-event-bazaar-stash", "run-event-bazaar-sell-gear", "run-event-bazaar-sell-collection", "run-event-bazaar-sell-treasure", "run-event-bazaar-sell-maindeck", "run-event-bazaar-sell-empty", "run-event-chest-open", "run-event-dungeon-prize", "run-event-dungeon-prize-picked", "run-event-mystery", "run-event-story", "run-event-story-told", "run-event-dungeon", "run-event-mystery-ambush", "run-event-mystery-team", "run-event-mystery-team4", "run-event-mystery-pvp", "run-event-mystery-miniboss", "run-event-dungeon-elite",
        "run-reward-pick", "run-reward-level", "run-reward-pack", "run-reward-pack-kind", "run-reward-pack-story", "run-deck-editor-new", "run-reward-none", "run-over", "run-over-paid", "run-floor-cleared",
        // 0.8.4.3 E6 (W5): the page count went up by these 7 pages (team tournaments and the room of 32); the WPF set has the same names (Shots.TeamPages).
        "tournament-team-lobby", "tournament-team-standings", "tournament-team-over", "modes-lobby32", "lobby-sitout32", "tournament-lobby32", "tournament-team-lobby32" };

    /// <summary>How near two sequential in-process renders must be. Across separate processes every picture is byte-for-byte identical (measured: all 93 <c>--shot</c> PNGs
    /// from two runs compare equal with <c>cmp</c>), so the product is deterministic. Within one process two sequential renders can wander by a single antialiased edge pixel
    /// of the 4x-MSAA resolve (a 1-ULP vertex difference from JIT tiering flips one sample's coverage); this appears only when the suite has run the render path hot beforehand.
    /// A real content change moves hundreds of pixels (a shifted glyph) to thousands (a page that fell back to blank), so a cap of a few pixels per page tolerates the wander while
    /// still failing on any genuine difference.</summary>
    private const int MaxWanderPixelsPerPage = 8;

    /// <summary>A pixel off by this many colour levels or fewer in every channel is the rounding of that same resolve, not a difference (0.8.4.2 C1, MEASURED: the card level
    /// bar drawn earlier in the run makes 9 edge pixels of the disabled "Start the duel" button on lobby-host-no-hamachi flip by exactly 1 level between runs, with
    /// bit-identical draw commands; it follows wglMakeCurrent on the GPU's 4x resolve). A real content change moves pixels by far more than 1 level.</summary>
    private const int MaxWanderLevels = 1;

    /// <summary>One throw-away full render before the pages are compared, so the render path and glyph atlases are warm when the compared runs are taken.</summary>
    private static readonly Lazy<bool> Warm = new(() =>
    {
        PageShots.Render(W, H).ToList();        // render EVERY page once so each page's atlas is fully grown before any run is compared (the atlas grows as new glyphs appear)
        return true;
    });

    private static readonly Lazy<List<(string Name, byte[] Rgba)>> First = new(() => Warm.Value ? PageShots.Render(W, H).ToList() : throw new InvalidOperationException());

    /// <summary>How many different colours a picture holds (capped): the empty felt holds one.</summary>
    private static int Colours(byte[] rgba, int cap = 4096)
    {
        var seen = new HashSet<uint>();
        for (int i = 0; i + 3 < rgba.Length && seen.Count < cap; i += 4)
            seen.Add((uint)(rgba[i] | rgba[i + 1] << 8 | rgba[i + 2] << 16 | rgba[i + 3] << 24));
        return seen.Count;
    }

    /// <summary>What the test calls a drawn page: well more than a flat colour or a few lines.</summary>
    private static bool IsDrawn(byte[] rgba, int width, int height) => rgba.Length == width * height * 4 && Colours(rgba) >= 200;

    /// <summary>How many pixels differ by more than <see cref="MaxWanderLevels"/> between two pictures of one size, and the box round them (for the message of a failure).</summary>
    private static (int Count, string Message) Difference(byte[] a, byte[] b)
    {
        int count = 0, x0 = W, y0 = H, x1 = -1, y1 = -1, most = 0;
        for (int p = 0; p < Math.Min(a.Length, b.Length) / 4; p++)
        {
            int off = 0;
            for (int c = 0; c < 4; c++) off = Math.Max(off, Math.Abs(a[p * 4 + c] - b[p * 4 + c]));
            if (off <= MaxWanderLevels) continue;
            count++;
            most = Math.Max(most, off);
            (x0, y0, x1, y1) = (Math.Min(x0, p % W), Math.Min(y0, p / W), Math.Max(x1, p % W), Math.Max(y1, p / W));
        }
        return (count, $"{count} pixels differ by more than {MaxWanderLevels} colour level, in x {x0}-{x1}, y {y0}-{y1}, by at most {most}");
    }

    [Fact]
    public void Every_wpf_page_is_in_the_set_under_the_same_name()
    {
        foreach (string name in WpfNames) Assert.Contains(name, PageShots.Names);
        Assert.Contains("badges", PageShots.Names);
        Assert.Contains("replays", PageShots.Names);
        foreach (string name in NewStates) Assert.Contains(name, PageShots.Names);
        Assert.Equal(PageShots.Names.Count, PageShots.Names.Distinct().Count());
    }

    [Fact]
    public void Each_page_is_made_in_the_order_of_the_names_and_none_throws()
    {
        Assert.Equal(PageShots.Names, First.Value.Select(p => p.Name).ToArray());
    }

    [Fact]
    public void Each_page_is_drawn_not_blank_at_1280x720()
    {
        foreach (var (name, rgba) in First.Value)
            Assert.True(IsDrawn(rgba, W, H), $"{name} came out blank or the wrong size ({rgba.Length} bytes, {Colours(rgba)} colours)");
    }

    [Fact]
    public void Control_an_empty_page_is_told_apart_from_a_drawn_one()
    {
        var blank = ChromeSheet.Render(new Canvas { Width = W, Height = H }, W, H);
        Assert.False(IsDrawn(blank, W, H), "the check lets an empty page through");
        Assert.True(Colours(blank) < 10);
        Assert.True(IsDrawn(First.Value.First(p => p.Name == "title").Rgba, W, H));
        Assert.False(IsDrawn(new byte[10], W, H));
    }

    [Fact]
    public void Pages_differ_from_each_other()
    {
        // A page that fell back to another one would pass the blank check; the lobby of a host and of a guest, and the first and the last tournament page, must not be the same picture.
        byte[] Of(string name) => First.Value.First(p => p.Name == name).Rgba;
        Assert.False(Of("lobby-host").AsSpan().SequenceEqual(Of("lobby-guest")));
        Assert.False(Of("lobby-host").AsSpan().SequenceEqual(Of("lobby-host-no-hamachi")));
        Assert.False(Of("tournament-drawn").AsSpan().SequenceEqual(Of("tournament-over")));
        Assert.False(Of("stats").AsSpan().SequenceEqual(Of("stats-empty")));
        Assert.False(Of("decks").AsSpan().SequenceEqual(Of("decks-ready-made")));
        // The new states are not the page they start from: the boss lobby is not the plain one, the cover is up on the editor, the draft is its own page.
        Assert.False(Of("lobby-boss").AsSpan().SequenceEqual(Of("lobby-host")));
        Assert.False(Of("lobby-all-cards").AsSpan().SequenceEqual(Of("lobby-host")));
        Assert.False(Of("deck-editor-minion-spells").AsSpan().SequenceEqual(Of("deck-editor")));
        Assert.False(Of("draft-create-deck").AsSpan().SequenceEqual(Of("deck-editor")));
        // 0.8.4.1: the read-only rules are not the editable ones, the lobby's boss list and computer editors are over the lobby, not the lobby.
        Assert.False(Of("rules-read-only").AsSpan().SequenceEqual(Of("rules")));
        Assert.False(Of("rules-stats-read-only").AsSpan().SequenceEqual(Of("rules-read-only")));
        Assert.False(Of("lobby-boss-list").AsSpan().SequenceEqual(Of("lobby-host")));
        Assert.False(Of("lobby-computer-editor").AsSpan().SequenceEqual(Of("lobby-computers")));
        Assert.False(Of("lobby-boss-computer-editor").AsSpan().SequenceEqual(Of("lobby-computer-editor")));
        Assert.False(Of("boss-list-modes").AsSpan().SequenceEqual(Of("computers")));
    }

    [Fact]
    public void Control_the_wander_allowance_still_catches_real_differences()
    {
        // One level is wander, two levels count, and two pages that really differ are far over the cap.
        var a = new byte[W * H * 4];
        var oneLevel = (byte[])a.Clone();
        for (int p = 0; p < 100; p++) oneLevel[p * 4] = 1;
        Assert.Equal(0, Difference(a, oneLevel).Count);
        var twoLevels = (byte[])a.Clone();
        for (int p = 0; p < 9; p++) twoLevels[p * 4 + 2] = 2;
        Assert.Equal(9, Difference(a, twoLevels).Count);
        byte[] Of(string name) => First.Value.First(p => p.Name == name).Rgba;
        Assert.True(Difference(Of("lobby-host"), Of("lobby-host-no-hamachi")).Count > 10 * MaxWanderPixelsPerPage);
    }

    [Fact]
    public void A_second_run_gives_the_same_pictures()
    {
        var second = PageShots.Render(W, H).ToList();
        Assert.Equal(First.Value.Count, second.Count);
        for (int i = 0; i < second.Count; i++)
        {
            Assert.Equal(First.Value[i].Name, second[i].Name);
            // Near-identical: at most a few antialiased edge pixels may wander (see MaxWanderPixelsPerPage). Separate processes are byte-for-byte identical; this guards the in-process path.
            var (count, message) = Difference(First.Value[i].Rgba, second[i].Rgba);
            Assert.True(count <= MaxWanderPixelsPerPage, $"{second[i].Name} is not the same twice: {message} (more than the {MaxWanderPixelsPerPage}-pixel antialiasing wander allowed)");
        }
    }

    [Fact]
    public void Write_makes_one_png_per_page_per_size_with_the_wpf_file_names()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-pageshots-" + Guid.NewGuid().ToString("N"));
        try
        {
            var files = PageShots.Write(folder, new[] { (640, 360) });
            Assert.Equal(PageShots.Names.Count, files.Count);
            foreach (string name in PageShots.Names)
            {
                string path = Path.Combine(folder, $"{name}_640x360.png");
                Assert.True(File.Exists(path), path);
                var head = File.ReadAllBytes(path).AsSpan(0, 8).ToArray();
                Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, head);
            }
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
