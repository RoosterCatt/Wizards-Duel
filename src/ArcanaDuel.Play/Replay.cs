using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>One thing a person did in a duel: a choice, or leaving it.</summary>
public sealed record ReplayMove(Seat Place, SeatChoice? Choice = null, bool Gone = false, bool Fled = false)
{
    /// <summary>They were gone and are back, and choose again from this round on.</summary>
    public int? BackFrom { get; init; }
}

/// <summary>A saved duel (user, 2026-12-05): its plan and every choice of every person, in the order each of them made them. Computer wizards
/// need nothing: they choose the same from the same plan. Played back as a duel that is watched, so it goes exactly as it went, as long as
/// the rules are the same. <see cref="Version"/> and <see cref="Stamp"/> say which game saved it.</summary>
/// <param name="ViewFrom">The place it is seen from: the person who saved it, side A for somebody who watched.</param>
public sealed record Replay(string Version, string Stamp, string Title, DateTime Saved, DuelPlan Plan, Seat ViewFrom, IReadOnlyList<ReplayMove> Moves)
{
    public const string Extension = ".wdreplay";

    /// <summary>The rules and cards are the ones of this copy of the game, so it goes as it went. Otherwise it may go differently.</summary>
    [JsonIgnore] public bool SameGame => Stamp == GameStamp.Value;

    /// <summary>[task 6.4] The pieces the wizards wear (<see cref="SeatPlan.GearIds"/>), whole: the pool file they came from may be another one by now, or that of somebody else. null = nobody wears any.</summary>
    public IReadOnlyList<Gear>? Gear { get; init; }

    /// <summary>[user 2026-12-23] Who came into the duel while it ran. null = nobody.</summary>
    public IReadOnlyList<DuelJoin>? Joins { get; init; }

    /// <summary>The plan with everybody who came later.</summary>
    [JsonIgnore] public DuelPlan WholePlan => (Joins ?? Array.Empty<DuelJoin>()).Aggregate(Plan, (p, j) => p.With(j));

    internal static IReadOnlyList<Gear>? WornIn(ContentPack pack, DuelPlan plan) =>
        plan.SideA.Concat(plan.SideB).SelectMany(s => s.GearIds ?? Array.Empty<string>()).Distinct().Select(pack.GearById).ToArray() is { Length: > 0 } worn ? worn : null;

    /// <summary>The pack this duel is played with: the pieces it was fought with, in the place of those of the pack.</summary>
    private static ContentPack PackOf(ContentPack pack, Replay replay) =>
        replay.Gear is not { } worn ? pack : pack with { Gear = worn.Concat(pack.Gear.Where(g => worn.All(w => w.Id != g.Id))).ToArray() };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 32,
        WriteIndented = false,
        IncludeFields = true,       // the item cards of a piece are pairs, and those have fields only
    };

    internal static string StampNow => GameStamp.Value;

    /// <summary>"Ben won the duel you watched.", from the title of that duel and the side that won it (0 or 1).</summary>
    public static string WonLine(string title, int winner)
    {
        ArgumentNullException.ThrowIfNull(title);
        var sides = title.Split(" against ");
        string who = winner == 0 ? sides[0] : sides[^1];
        return $"{char.ToUpperInvariant(who[0])}{who[1..]} won the duel you watched.";
    }

    /// <summary>"Ben and Cleo against Aric, Damp Imp and a computer wizard": the people, or the names of the computers and of the creatures.</summary>
    public static string TitleOf(DuelPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string Name(SeatPlan s) => s.Person ?? s.Called ?? SampleContent.StarterPack.Characters.FirstOrDefault(c => c.Id == s.Character)?.Build.Name ?? "a computer wizard";
        string Side(IReadOnlyList<SeatPlan> side)
        {
            var names = side.Select(Name).ToArray();
            return names.Length < 3 ? string.Join(" and ", names) : $"{string.Join(", ", names[..^1])} and {names[^1]}";
        }
        return $"{Side(plan.SideA)} against {Side(plan.SideB)}";
    }

    public void Save(string path)
    {
        string temp = path + ".part";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Reads a replay. Null with a reason in plain words when the file is not one this version can play.</summary>
    public static Replay? Load(ContentPack pack, string path, out string? whyNot)
    {
        ArgumentNullException.ThrowIfNull(pack);
        whyNot = "This file is not a replay this version can play.";
        Replay? replay;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { whyNot = "The replay is not there any more."; return null; }
            if (info.Length > 8_000_000) return null;
            replay = JsonSerializer.Deserialize<Replay>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
        if (replay is null || !IsSane(pack, replay)) return null;
        whyNot = null;
        return replay;
    }

    private static bool IsSane(ContentPack pack, Replay r)
    {
        if (r is not { Version: not null, Stamp: not null, Title: not null, Plan: { } plan, Moves: not null }) return false;
        if (r.Joins is { } joins && (joins.Count > DuelChoices.MaxSide || joins.Any(j => j is not { Wizard.Person: not null, Round: > 1 }) || joins.Where((j, i) => j.Place != new Seat(0, plan.SideA?.Count + i ?? 0)).Any())) return false;
        if (plan is not { SideA: { Count: >= 1 and <= DuelChoices.MaxSide }, SideB: { Count: >= 1 and <= DuelChoices.MaxSide } } || !Enum.IsDefined(plan.Format) || plan.Stats is { IsSane: false } || !plan.HasSaneTurns || !DuelSetup.HasCharacters(pack, plan) || !DuelSetup.HasSaneSchools(plan)) return false;
        plan = r.WholePlan;
        if (plan.SideA.Count > DuelChoices.MaxSide || plan.SideB.Count > DuelChoices.MaxSide) return false;
        if (!plan.SideA.Concat(plan.SideB).All(s => s is not null && (s.Deck is null || s.Deck.School == s.School)) || !plan.HasSaneStart) return false;
        if (r.ViewFrom.Team is not (0 or 1) || r.ViewFrom.Position < 0 || r.ViewFrom.Position >= (r.ViewFrom.Team == 0 ? plan.SideA : plan.SideB).Count) return false;
        if (r.Gear is { } worn && !worn.All(g => g is { Id: not null, ItemCards: not null } && g.ItemCards.All(c => pack.Spells.Any(s => s.Id == c.SpellId)))) return false;
        var own = PackOf(pack, r);
        if (!DuelSetup.HasGear(own, plan)) return false;
        // [task 7.8] A fight of a run has the deck of the run: from floor 3 on it starts with more cards than a deck of the player may have.
        var most = Runs.MostInDeck(own);
        if (!plan.SideA.Concat(plan.SideB).All(s => s.Deck is null || DeckRules.IsFine(pack, s.Deck) || DeckRules.IsFine(own, s.Deck, most))) return false;
        return r.Moves.All(m => m is not null && (m.Gone || m.Choice is not null || m.BackFrom is > 0));
    }

    /// <summary>Starts the duel and feeds it every move: it then goes on by itself, at the pace the screen takes its steps.</summary>
    public DuelSession Play(ContentPack pack)
    {
        var session = DuelSession.Watch(PackOf(pack, this), Plan, ViewFrom, enters: Joins?.FirstOrDefault(j => j.Place == ViewFrom));
        var people = WholePlan.People.ToHashSet();
        session.Exclusive(() =>         // all at once: it must know that somebody comes back before it plays on without them
        {
            foreach (var join in Joins ?? Array.Empty<DuelJoin>()) session.FeedJoin(join);
            foreach (var move in Moves)
            {
                if (!people.Contains(move.Place)) continue;
                if (move.BackFrom is { } round) session.FeedBack(move.Place, round);
                else if (move.Gone) session.FeedGone(move.Place, move.Fled);
                else session.Feed(move.Place, move.Choice!);
            }
        });
        return session;
    }
}

/// <summary>The replays in one folder, newest first.</summary>
public sealed class ReplayBook(string folder)
{
    public string Folder { get; } = folder;

    /// <summary>A replay on the list: where it is, and what it says (null when the file could not be read).</summary>
    public sealed record Entry(string Path, Replay? Replay, string? WhyNot);

    public IReadOnlyList<Entry> All(ContentPack pack)
    {
        if (!Directory.Exists(Folder)) return Array.Empty<Entry>();
        return Directory.EnumerateFiles(Folder, "*" + Replay.Extension)
            .Select(p => (Path: p, When: File.GetLastWriteTimeUtc(p)))
            .OrderByDescending(p => p.When)
            .Select(p => { var r = Replay.Load(pack, p.Path, out var why); return new Entry(p.Path, r, why); })
            .ToArray();
    }

    /// <summary>Saves it under a name made of the time and the title. Gives the path.</summary>
    public string Save(Replay replay)
    {
        ArgumentNullException.ThrowIfNull(replay);
        Directory.CreateDirectory(Folder);
        var bad = System.IO.Path.GetInvalidFileNameChars();
        string title = new string(replay.Title.Select(c => bad.Contains(c) ? ' ' : c).ToArray()).Trim();
        if (title.Length > 60) title = title[..60].Trim();
        string name = $"{replay.Saved.ToLocalTime():yyyy-MM-dd HH-mm-ss} {title}";
        string path = System.IO.Path.Combine(Folder, name + Replay.Extension);
        for (int i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(Folder, $"{name} ({i}){Replay.Extension}");
        replay.Save(path);
        return path;
    }

    /// <summary>Removes a replay of this folder for good.</summary>
    public void Delete(string path)
    {
        if (string.Equals(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)), System.IO.Path.GetFullPath(Folder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(Replay.Extension, StringComparison.OrdinalIgnoreCase))
            File.Delete(path);
    }
}
