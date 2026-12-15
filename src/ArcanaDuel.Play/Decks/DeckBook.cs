using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>The decks of one player: the ready-made ones everybody has, the player's own, and which one is played with each school.
/// Every change is saved at once, in a file of its own beside the player's duels. A file that cannot be read is put aside, never written over.
/// All versions of the game share the file: a deck that is not changed here is written back exactly as it was read, with cards only a later
/// version knows.</summary>
public sealed class DeckBook
{
    private sealed record Kept(IReadOnlyList<JsonElement> Decks, IReadOnlyDictionary<string, string> Chosen);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ContentPack _pack;
    private readonly string _path;
    private readonly List<Deck> _own = new();
    private readonly Dictionary<Deck, JsonElement> _asRead = new(ReferenceEqualityComparer.Instance);   // a changed deck is another object
    private readonly List<(string? Id, JsonElement Deck)> _notForHere = new();                          // decks this version cannot show
    private readonly Dictionary<string, string> _chosen = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="folder">Where the players are kept.</param>
    public DeckBook(ContentPack pack, string folder, string playerName)
    {
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        ArgumentNullException.ThrowIfNull(folder);
        // The same prefix idea as the player files: some names are not allowed as files.
        _path = Path.Combine(folder, $"decks-{PlayerName.Key(playerName)}.json");
        Read();
    }

    /// <summary>False when the last change could not be written to the file.</summary>
    public bool IsSaved { get; private set; } = true;

    public IReadOnlyList<Deck> Ready(string school) => DeckRules.Ready(_pack, school);

    public IReadOnlyList<Deck> Own(string school) =>
        _own.Where(d => string.Equals(d.School, school, StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>The player's own decks of every school.</summary>
    public IReadOnlyList<Deck> HomeMade => _own.ToArray();

    public bool IsOwn(Deck deck) => _own.Any(d => d.Id == deck.Id);

    /// <summary>The deck this player uses with a school: the one picked last, or the first ready-made one.</summary>
    public Deck Chosen(string school)
    {
        var all = Own(school).Concat(Ready(school)).ToArray();
        return all.FirstOrDefault(d => d.Id == _chosen.GetValueOrDefault(school)) ?? Ready(school)[0];
    }

    /// <summary>The chosen deck of every school.</summary>
    public IReadOnlyDictionary<string, Deck> ChosenDecks =>
        DuelSetup.Schools.ToDictionary(s => s, Chosen, StringComparer.OrdinalIgnoreCase);

    /// <summary>Why the deck the player uses with this school is no good for a duel, or null. Nothing is wrong with a random school.</summary>
    /// <param name="cards">The cards (their levels) the duel is played with; null = this book's own pack. An ONLINE lobby passes its own (built-in) cards, so the hint
    /// matches what the lobby really enforces and not the live solo levels this book was made with (E7c-q2).</param>
    public string? Problem(string? school, DuelFormat format, int level, ContentPack? cards = null)
    {
        if (school is null) return null;
        var pack = cards ?? _pack;
        var deck = DeckRules.FillUp(pack, Chosen(school), format, level);
        return DeckRules.CanBePlayed(pack, deck, format, level) ? null
            : $"This duel needs at least {CardPiles.MaxHand} cards that are allowed in it at level {level}, with an attack among them.";
    }

    public void Choose(Deck deck)
    {
        _chosen[deck.School] = deck.Id;
        Save();
    }

    /// <summary>A new deck with no cards.</summary>
    public Deck Create(string school, string name) => Keep(DeckRules.New(NewId(), FreeName(school, name), school));

    /// <summary>A copy as the player's own deck, ready to be changed.</summary>
    public Deck Copy(Deck deck) => Keep(DeckRules.New(NewId(), FreeName(deck.School, deck.Name), deck.School) with
    {
        Cards = deck.Cards, SideCards = deck.SideCards,
    });

    /// <summary>Takes over a changed deck of the player's own, by its id.</summary>
    public void Update(Deck deck)
    {
        int at = _own.FindIndex(d => d.Id == deck.Id);
        if (at < 0) throw new ArgumentException("Only the player's own decks can be changed.", nameof(deck));
        _own[at] = deck;
        Save();
    }

    public void Delete(Deck deck)
    {
        if (_own.RemoveAll(d => d.Id == deck.Id) == 0) return;
        if (_chosen.GetValueOrDefault(deck.School) == deck.Id) _chosen.Remove(deck.School);   // the next new deck may get the same id
        Save();
    }

    private Deck Keep(Deck deck)
    {
        _own.Add(deck);
        Save();
        return deck;
    }

    private string NewId()
    {
        int n = 1;
        while (_own.Any(d => d.Id == $"own.{n}") || _notForHere.Any(d => d.Id == $"own.{n}")) n++;
        return $"own.{n}";
    }

    /// <summary>The name, or with a number behind it when the school already has a deck called that.</summary>
    private string FreeName(string school, string wanted)
    {
        string name = DeckRules.CleanName(wanted) ?? "My deck";
        var taken = Own(school).Concat(Ready(school)).Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int n = 2; taken.Contains(name); n++)
        {
            string end = $" {n}";
            string start = DeckRules.CleanName(wanted) ?? "My deck";
            name = start[..Math.Min(start.Length, DeckRules.MaxNameLength - end.Length)].TrimEnd() + end;
        }
        return name;
    }

    // ---- the file ----

    private void Read()
    {
        try
        {
            if (!File.Exists(_path)) return;
            if (JsonSerializer.Deserialize<Kept>(File.ReadAllText(_path), Json) is { Decks: not null, Chosen: not null } kept)
            {
                foreach (var (raw, deck) in kept.Decks.Select(raw => (raw, raw.Deserialize<Deck>(Json))).ToArray())
                {
                    if (deck is null) continue;
                    if (DeckRules.Tidy(_pack, deck) is not { } tidy) _notForHere.Add((deck.Id, raw));
                    else if (_own.All(d => d.Id != tidy.Id))
                    {
                        _own.Add(tidy);
                        _asRead[tidy] = raw;
                    }
                }
                foreach (var (school, id) in kept.Chosen) _chosen[school] = id;
                return;
            }
        }
        catch (JsonException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _locked = true;
            IsSaved = false;
            return;
        }
        try { File.Move(_path, $"{_path}.broken-{DateTime.UtcNow:yyyyMMddHHmmssfff}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _locked = true; IsSaved = false; }
    }

    private bool _locked;       // the file is there but could not be read: somebody's decks, never written over

    private void Save()
    {
        IsSaved = false;
        if (_locked) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = $"{_path}.{Environment.ProcessId}.tmp";
            var decks = _own.Select(d => _asRead.TryGetValue(d, out var raw) ? raw : JsonSerializer.SerializeToElement(d, Json))
                .Concat(_notForHere.Select(d => d.Deck)).ToArray();
            File.WriteAllText(temp, JsonSerializer.Serialize(new Kept(decks, _chosen), Json));
            File.Move(temp, _path, overwrite: true);
            IsSaved = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
