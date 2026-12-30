using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>One effect on a wizard, ready to draw: its always-visible label, its hover sentence, a glyph, and the colour
/// to tint it (the school's, or a neutral tone for a school-less effect). Colour is never the only signal — the label and
/// glyph carry the meaning too.</summary>
public sealed record EffectChip(
    string Label, string Sentence, IconKind Icon, string ColourHex, bool IsBuff, bool IsDebuff);

/// <summary>A chosen spell beside a plate: the card, and the signs of the places it goes to (team, mark 1 to 4).</summary>
public sealed record ChosenCard(Spell Spell, IReadOnlyList<(int Team, int Mark)> Targets);

/// <summary>One pip marker: power pips and school pips are drawn differently in shape, not only colour.</summary>
/// <param name="School">The school of a school pip.</param>
public readonly record struct PipMark(bool IsPower, string? School = null);

/// <summary>A wizard's whole readout as plain data: name, school, health, pips and effects.</summary>
public sealed record WizardChrome(
    Seat Seat, string Name, string SchoolId, string SchoolName, string ColourHex,
    int Health, int MaxHealth, double HealthFraction, string HealthText,
    IReadOnlyList<PipMark> Pips, IReadOnlyList<EffectChip> Effects, bool IsDefeated, bool IsPlayer, int Mark, int Level)
{
    /// <summary>The badge the person wears under their name, and their plate trim (user, 2026-12-05, item 15).</summary>
    public string? Badge { get; init; }
    public PlateLook? Trim { get; init; }

    /// <summary>The mana left, for the blue number beside the health: only on the player's own side (ours) and only for wizards that have mana, else "".</summary>
    public string ManaText { get; init; } = "";

    /// <summary>"2 pips, 1 power pip, 1 Fire pip".</summary>
    public string PipWords
    {
        get
        {
            var parts = Pips.Where(p => p.School is not null).GroupBy(p => p.School!).Select(g => (g.Count(), $"{Palette.SchoolName(g.Key)} pip"))
                .Append((Pips.Count(p => p.IsPower), "power pip")).Append((Pips.Count(p => !p.IsPower && p.School is null), "pip"));
            return string.Join(", ", parts.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}{(p.Item1 == 1 ? "" : "s")}"));
        }
    }

    public string Title => Shape is { } s ? $"{s.Kind.Name} ({SchoolName}), {Times(s.RoundsLeft, "round")} left" : Minion is { } m ? $"{SchoolName} minion, rank {m.Rank}"
        : Boss is not null ? $"{SchoolName} boss, level {Level}" : $"{SchoolName} wizard, level {Level}";

    /// <summary>Whether a plate and its hover would show the same (every snapshot has lists of its own, so == says no). What goes round it in the ring does not count.</summary>
    public bool LooksLike(WizardChrome other) =>
        Pips.SequenceEqual(other.Pips) && Effects.SequenceEqual(other.Effects) && Weaknesses.SequenceEqual(other.Weaknesses) && Same(Chosen, other.Chosen)
        && this with { Pips = other.Pips, Effects = other.Effects, Weaknesses = other.Weaknesses, Chosen = other.Chosen, Look = other.Look, Wearing = other.Wearing } == other;

    public static bool Same(ChosenCard? a, ChosenCard? b) => a == b || (a is not null && b is not null && a.Spell == b.Spell && a.Targets.SequenceEqual(b.Targets));

    /// <summary>What goes round it in the ring.</summary>
    public ArenaLook Look { get; init; } = ArenaLook.Nothing;

    /// <summary>The spell this wizard of the own side chose and has not cast, and the places it is aimed at (item 14b). Null = none.</summary>
    public ChosenCard? Chosen { get; init; }

    /// <summary>A click on its plate shows all its numbers (<see cref="DuelSession.StatsOf"/>): the wizards of the own side.</summary>
    public bool HasStats { get; init; }

    /// <summary>What the hover of the plate says besides who it is and what is on it: the spell a minion casts next, and that the name can be clicked.</summary>
    public IReadOnlyList<string> TipLines
    {
        get
        {
            var lines = new List<string>(3);
            if (Badge is not null) lines.Add($"Wears the badge {Badge}.");
            if (Minion is not null && Chosen is { } next) lines.Add($"Casts next: {next.Spell.Name}");
            if (HasStats) lines.Add("Click the name for all stats.");
            return lines;
        }
    }

    /// <summary>What it is besides a name and a school, when it is a minion.</summary>
    public MinionView? Minion { get; init; }

    /// <summary>What it is instead of a wizard for now.</summary>
    public ShapeView? Shape { get; init; }

    /// <summary>What it takes more damage from, as the hover says it: "Takes 45% more from storm".</summary>
    public IReadOnlyList<string> Weaknesses { get; init; } = Array.Empty<string>();

    /// <summary>The boss it is, as <c>boss.death</c> (boss-4v8.md): it has its own figure. Null for anybody else.</summary>
    public string? Boss { get; init; }

    /// <summary>Its team of four does not cast this round (4 against 8); the plate says "rests".</summary>
    public bool IsResting { get; init; }

    /// <summary>A variant of a run's enemy: the character whose drawing it wears (<see cref="WizardView.Looks"/>).</summary>
    public string? Looks { get; init; }

    /// <summary>The looks of the gear it wears, drawn on its figure (<see cref="WizardView.Wearing"/>). A shape or a minion stands as its own picture and shows none.</summary>
    public IReadOnlyList<string> Wearing { get; init; } = Array.Empty<string>();

    /// <summary>The picture that stands in the ring instead of a wizard, or null. A run's enemy stands as its drawing <c>foe.&lt;slug&gt;</c> (<see cref="Play.Roguelike.RunFoes.DrawingOf"/>);
    /// the figure draws a plain wizard when there is no such drawing.</summary>
    public string? Picture => Shape?.Kind.Id ?? Minion?.Kind.Id ?? (Boss is { } b && b.StartsWith("rogue.", StringComparison.Ordinal) ? Play.Roguelike.RunFoes.DrawingOf(b, Looks) : Boss);

    /// <summary>True when the picture is a whole figure drawn full size (a shape or a boss), not a small minion.</summary>
    public bool IsFigure => Shape is not null || (Minion is null && Boss is not null);

    /// <summary>What stands where a wizard's pips are: for a minion what is left of its work.</summary>
    public string PipNote => Minion switch
    {
        null => "no pips",
        { Arriving: true } => "starts next round",
        { BorrowedTurns: > 0 } m => $"works for {(Seat.Team == 0 ? "them" : "you")}, {Times(m.BorrowedTurns, "turn")}",
        { CastsLeft: var left } => $"Spells left: {left}",
    };

    /// <summary>The same where there is little room.</summary>
    public string ShortPipNote => Minion switch
    {
        null => "no pips",
        { Arriving: true } => "next round",
        { BorrowedTurns: > 0 } => Seat.Team == 0 ? "for them" : "for you",
        { CastsLeft: var left } => $"Spells left: {left}",
    };

    /// <summary>What a minion does, for the hover. Null for a wizard.</summary>
    public string? Work => Minion is { } m ? $"{MinionText.Who(m.Kind)}. It casts, turn by turn: {MinionText.InOneLine(m.Kind)}."
        : Shape is { } s ? $"{Name} is {MinionText.Who(s.Kind)}, for {Times(s.RoundsLeft, "more round")}.{string.Concat(MinionText.Traits(s.Kind).Select((t, i) => (i == 0 ? " It has: " : ", ") + t))}" : null;

    private static string Times(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
}

/// <summary>A card's whole face as plain data (what the 2D card prints), from <see cref="CardText"/> plus our palette.</summary>
public sealed record CardFace(
    int Id, string Title, string SchoolId, string ColourHex, string Cost, string Kind,
    IReadOnlyList<string> Lines, string Accuracy, string Where, string? CopyLimit,
    bool IsTreasure, bool CanPay, IconKind KindIcon,
    bool Standard, bool Advanced, int? AdvancedLevel, string SpellId, bool TooHigh)
{
    /// <summary>The school of every school pip it asks for besides <see cref="Cost"/>, and "shadow" for every shadow pip.</summary>
    public IReadOnlyList<string> SchoolPips { get; init; } = Array.Empty<string>();
    public string CostWords { get; init; } = "";

    /// <summary>The wizard level in the card's level box (<see cref="Spell.Level"/>), or null: an empty box.</summary>
    public int? Level { get; init; }

    /// <summary>The name of the card that was put on it, or null.</summary>
    public string? EnchantName { get; init; }

    /// <summary>A damage card with a card on it that adds damage: in the new look it is drawn wild (user 2026-12-23).</summary>
    public bool Wild => SunDamage > 0;

    /// <summary>The damage of the card on it that adds damage, 0 when there is none: the spikes of its sun edge grow with it.</summary>
    public int SunDamage { get; init; }

    /// <summary>The pips for it are there, the mana is not (<see cref="CardView.TooLittleMana"/>).</summary>
    public bool TooLittleMana { get; init; }

    /// <summary>The minions it can bring, to show what they cast.</summary>
    public IReadOnlyList<MinionKind> Minions { get; init; } = Array.Empty<MinionKind>();

    /// <summary>The colour of the wizards who make it out of two others, for a card that is in no deck.</summary>
    public string? MakerHex { get; init; }

    /// <summary>A, B or C on a card of which there are several versions, or null.</summary>
    public string? Letter { get; init; }

    /// <summary>How many versions this card stands for where all of them are one card.</summary>
    public int Versions { get; init; } = 1;

    /// <summary>What it is made of, or null.</summary>
    public string? MadeOf { get; init; }

    /// <summary>What it can become together with another card, one line for each.</summary>
    public IReadOnlyList<string> Fuses { get; init; } = Array.Empty<string>();

    /// <summary>The other one is in the hand too.</summary>
    public bool FusesNow { get; init; }

    /// <summary>A piece of gear brings it into the deck: it has <see cref="Palette.ItemCard"/> instead of the colour of its school, and takes no enchant.</summary>
    public bool IsItem { get; init; }

    /// <summary>In this duel it cannot be cast, only fused.</summary>
    public bool OnlyForFusing { get; init; }

    /// <summary>Fast PvP's pierce for this card (0.2), shown in a box of its own at the bottom of the picture; 0 when none.</summary>
    public double FastPierce { get; init; }

    /// <summary>What it does, short and with signs (<see cref="CardSigns"/>): the text on the card. <see cref="Lines"/> say the same in words.</summary>
    public IReadOnlyList<string> Signs { get; init; } = Array.Empty<string>();
}

/// <summary>Turns Play's text helpers and snapshots into plain draw-ready models. Pure: no WPF, unit-tested.</summary>
public static class DisplayModels
{
    public static EffectChip Chip(CombatantEffect e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var info = EffectText.For(e);
        string colour = info.Schools.Count > 0 ? Palette.SchoolColour(info.Schools[0]) : NeutralFor(e.Kind);
        bool buff = e.Kind is CombatantEffectKind.Charm or CombatantEffectKind.HealWard ? e.Percent > 0 : e.Kind == CombatantEffectKind.Prism ? e.IsCharm : IsBuff(e.Kind);
        bool debuff = e.Kind is CombatantEffectKind.Charm or CombatantEffectKind.HealWard ? e.Percent < 0 : e.Kind == CombatantEffectKind.Prism ? !e.IsCharm : IsDebuff(e.Kind);
        return new EffectChip(info.Label, info.Sentence, info.Icon, colour, buff, debuff);
    }

    /// <summary>A spell that comes on the wizard's next turn.</summary>
    private static EffectChip Waiting(Spell spell) => new($"Next: {spell.Name}",
        $"{spell.FullName} is paid for. It comes on the next turn of this wizard, {(spell.Delay == Delay.Before ? "before" : "after")} the card of that turn.",
        IconKind.Waiting, Palette.SchoolColour(spell.SchoolId), IsBuff: true, IsDebuff: false);

    private static string NeutralFor(CombatantEffectKind kind) => kind switch
    {
        CombatantEffectKind.HealOverTime or CombatantEffectKind.HealWard => Palette.SchoolColour("life"),
        CombatantEffectKind.Aura or CombatantEffectKind.Taunt => Palette.Gold,
        CombatantEffectKind.Guardian or CombatantEffectKind.Pacified => Palette.SchoolColour("life"),
        CombatantEffectKind.Form or CombatantEffectKind.Contract or CombatantEffectKind.Pact => Palette.SchoolColour("shadow"),
        CombatantEffectKind.Stun or CombatantEffectKind.Spike or CombatantEffectKind.Beguiled or CombatantEffectKind.Confused => Palette.Danger,
        CombatantEffectKind.StunBlock or CombatantEffectKind.CounterCover => Palette.Felt2,
        _ => Palette.Neutral,
    };

    private static bool IsBuff(CombatantEffectKind kind) => kind
        is CombatantEffectKind.Blade or CombatantEffectKind.Shield or CombatantEffectKind.HealOverTime
        or CombatantEffectKind.StunBlock or CombatantEffectKind.Absorb or CombatantEffectKind.CounterCover or CombatantEffectKind.Form or CombatantEffectKind.Guardian;

    private static bool IsDebuff(CombatantEffectKind kind) => kind
        is CombatantEffectKind.Weakness or CombatantEffectKind.Trap or CombatantEffectKind.DamageOverTime
        or CombatantEffectKind.Stun or CombatantEffectKind.Counter or CombatantEffectKind.Spike or CombatantEffectKind.Beguiled or CombatantEffectKind.Confused or CombatantEffectKind.Contract;

    /// <summary>Shadow pips look like the pips of a school.</summary>
    private const string Shadow = "shadow";

    public static IReadOnlyList<PipMark> Pips(int plain, int power, IReadOnlyList<string>? schools = null, int shadow = 0)
    {
        var marks = new List<PipMark>();
        foreach (string s in schools ?? Array.Empty<string>()) marks.Add(new PipMark(false, s));
        for (int i = 0; i < power; i++) marks.Add(new PipMark(true));
        for (int i = 0; i < plain; i++) marks.Add(new PipMark(false));
        for (int i = 0; i < shadow; i++) marks.Add(new PipMark(false, Shadow));       // apart from the seven, so they come last
        return marks;
    }

    /// <summary>The same effects once, with how many there are, in the order they first come: "+35% Fire dealt, x2" (user, 2026-12-05).</summary>
    public static IReadOnlyList<(EffectChip Chip, int Count)> Grouped(IEnumerable<EffectChip> chips) =>
        chips.GroupBy(c => (c.Label, c.Sentence, c.Icon, c.ColourHex)).Select(g => (g.First(), g.Count())).ToArray();

    /// <summary>"+35% Fire dealt, x2".</summary>
    public static string Counted(EffectChip chip, int count) => count > 1 ? $"{chip.Label}, x{count}" : chip.Label;

    /// <summary>"6,400/6,400", as Wizard101 writes it.</summary>
    public static string HealthOf(int health, int most) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{health:N0}/{most:N0}");

    /// <summary>The same with what the wizard chose, from <see cref="DuelView.Plans"/>.</summary>
    public static WizardChrome Chrome(WizardView w, int sideSize, IReadOnlyList<PlanView> plans, int? ownTeam = null) =>
        plans.FirstOrDefault(p => p.Seat == w.Seat) is { } plan
            ? Chrome(w, sideSize, ownTeam) with { Chosen = new ChosenCard(plan.Spell, plan.Targets.Select(t => (t.Team, CircleLayout.Of(t, sideSize).Mark)).ToArray()) }
            : Chrome(w, sideSize, ownTeam);

    /// <param name="ownTeam">The side of whoever looks on: its wizards show their mana. null = nobody does.</param>
    public static WizardChrome Chrome(WizardView w, int sideSize, int? ownTeam = null)
    {
        ArgumentNullException.ThrowIfNull(w);
        double frac = w.MaxHealth > 0 ? Math.Clamp((double)w.Health / w.MaxHealth, 0.0, 1.0) : 0.0;
        var effects = w.Waiting.Select(Waiting).Concat(w.Effects.Select(Chip)).ToArray();
        var mark = CircleLayout.Of(w.Seat, sideSize).Mark;
        return new WizardChrome(
            w.Seat, w.Name, w.SchoolId, Palette.SchoolName(w.SchoolId), Palette.SchoolColour(w.SchoolId),
            w.Health, w.MaxHealth, frac, HealthOf(w.Health, w.MaxHealth),
            Pips(w.PlainPips, w.PowerPips, w.SchoolPips, w.ShadowPips), effects, w.IsDefeated, w.IsPlayer, mark, w.Level)
        {
            ManaText = w.Seat.Team == ownTeam && w.Mana is { } mana ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{mana}/{w.MaxMana}") : "",
            Minion = w.Minion, Shape = w.Shape, Boss = w.Boss, Looks = w.Looks, Wearing = w.Wearing, IsResting = w.IsResting, Look = ArenaSigns.Of(w),
            Weaknesses = MinionText.Weaknesses(w.Weaknesses).Select(s => char.ToUpperInvariant(s[0]) + s[1..]).ToArray(),
            Badge = w.Badge, Trim = Badges.FindLook(w.Look) is { } trim && (trim.School is null || trim.School == (w.OwnSchoolId ?? w.SchoolId)) ? trim : null,
        };
    }

    /// <summary>A card of the player's hand, with what it can become together with another one.</summary>
    public static CardFace HandFace(DuelView view, CardView card)
    {
        ArgumentNullException.ThrowIfNull(view);
        var fusions = view.Fusions.Where(f => f.CardId == card.Id).DistinctBy(f => f.Into.Family).ToArray();      // its versions are chosen while fusing
        return Face(card, view.Player.Level) with
        {
            FusesNow = fusions.Any(f => f.PartnerId is not null),
            Fuses = fusions.Select(f => $"Fuses with {(f.Into.Fusion!.A == card.Spell.Family ? f.Into.Fusion.NameB : f.Into.Fusion.NameA)} "
                + $"{(f.PartnerId is null ? "from your deck" : "in your hand")} into {f.Into.Name}.").ToArray(),
        };
    }

    /// <summary>The states of a card only the new look tells apart, for the card sheets: a damage card with each of the sun cards that add damage, a card made out of two, and an item card.</summary>
    public static IReadOnlyList<CardFace> NewLookStates(IReadOnlyList<Spell> pack, Spell sample)
    {
        int id = 50;
        var suns = pack.Where(s => s.IsEnchant).Select(s => (Card: s, Effect: (EnchantEffect)s.Effects[0])).Where(e => e.Effect.Damage > 0).OrderBy(e => e.Effect.Damage)
            .DistinctBy(e => e.Effect.Damage).Select(e => (e.Card, Made: e.Effect.On(sample))).Where(e => e.Made is not null)
            .Select(e => Face(new CardView(id++, e.Made!, false, true) { EnchantName = e.Card.Name }, 170));
        var fused = pack.Where(s => s.Fusion is not null && !s.GoesInDecks).Take(1).Select(s => Face(new CardView(id++, s, false, true), 170));
        return suns.Concat(fused).ToArray();
    }

    /// <summary>Whether a spell wears the wild look: a card that adds damage is on it (such a card only fits one that does damage).</summary>
    public static bool IsWild(Spell spell) => SunDamage(spell) > 0;

    /// <summary>The damage of the card on it that adds damage.</summary>
    public static int SunDamage(Spell spell) => spell.Enchant?.Damage ?? 0;

    /// <param name="level">The level of the wizard it is for: a card that PvP allows only to higher ones is marked.</param>
    public static CardFace Face(CardView card, int level)
    {
        ArgumentNullException.ThrowIfNull(card);
        var info = CardText.For(card.Spell, card.IsTreasure);
        var spell = card.Spell;
        return new CardFace(
            card.Id, info.Title, info.SchoolId, Palette.SchoolColour(info.SchoolId), info.Cost, info.Kind,
            info.Lines.Select(l => l.Text).ToArray(), info.Accuracy, info.Where, info.CopyLimit,
            card.IsTreasure, card.CanPay && !card.OnlyForFusing, info.KindIcon,
            Standard: spell.AllowedInPvE, Advanced: spell.AllowedInPvP, AdvancedLevel: spell.PvPLevel, SpellId: spell.PictureKey,
            TooHigh: DeckRules.IsAbove(spell, level))
        {
            SchoolPips = info.SchoolPips.Concat(Enumerable.Repeat(Shadow, info.ShadowPips)).ToArray(), CostWords = info.CostWords, Signs = CardSigns.Lines(spell), EnchantName = card.EnchantName, OnlyForFusing = card.OnlyForFusing, IsItem = card.IsItem || spell.ItemOnly, TooLittleMana = card.TooLittleMana, FastPierce = card.FastPierce,
            Level = spell.Level, Letter = spell.Letter, MadeOf = info.MadeOf, MakerHex = spell.GoesInDecks ? null : Palette.SchoolColour(spell.Fusion!.School),
            Minions = spell.Summons.Distinct().ToArray(), SunDamage = SunDamage(spell),
        };
    }

    /// <summary>The line of who goes first and the order, at most about two lines at the top of a duel (user 2026-12-07: nothing may squeeze the duel). What does not
    /// fit ends in "..." with the count left; <c>Full</c> is the whole line, for the hover.</summary>
    public static (string Shown, string Full) OrderLine(string first, IReadOnlyList<string> names, int maxChars = 118)
    {
        string full = $"{first}.   Order: {string.Join(", ", names)}";
        if (full.Length <= maxChars) return (full, full);
        for (int keep = names.Count - 1; keep > 0; keep--)
        {
            string shown = $"{first}.   Order: {string.Join(", ", names.Take(keep))}, ... ({names.Count - keep} more)";
            if (shown.Length <= maxChars) return (shown, full);
        }
        return ($"{first}.   Order: {names[0]}, ... ({names.Count - 1} more)", full);
    }
}

/// <summary>
/// What a plate says as the name and how the name is laid in lines (U13, 0.8.4.3). An enemy's plate shows the whole name (playtest of 0.8.4.4: "Static", "Twiggy" said
/// nothing). A wizard of the own side shows the first name alone (the room is small, as in the picture of
/// the game it follows), but that says nothing for a name whose first word is only an article or a title ("The", "Lord", "Dr.") and cuts a name that has a subtitle
/// ("Grimble Drudge, Master of Slightly Dead Things") down to its first word: those show the WHOLE name. A whole name that does not fit one line at <see cref="Floor"/>
/// (the smallest letter that is still easy to read) goes in up to <see cref="MostLines"/> lines at <see cref="Wrapped"/>, and the plate grows by <see cref="Extra"/>
/// for the lines it needs. A name that fits one line keeps the one line it had (shrunk evenly, never below the floor). Shared by the WPF and the Gl2D plate.
/// </summary>
public static class PlateName
{
    /// <summary>How high a capital is on a name of one line (the plates always did this), the smallest it may be shrunk to on one line, and its height on a line of several.</summary>
    public const double OneLine = 14.5, Floor = 10, Wrapped = 10.5;

    /// <summary>The most lines a name has, and how far two lines of a name are apart (from top to top).</summary>
    public const int MostLines = 3;
    public const double Pitch = 12.5;

    private static readonly string[] Titles = { "The", "Sir", "Lord", "Lady", "Dr." };

    /// <summary>True when a name starts with an article or a title ("The Great Pickle", "Sir Garlic-Breath"): its first word alone names nobody.</summary>
    public static bool StartsWithTitle(string name) => Array.Exists(Titles, t => string.Equals(t, name.Split(' ')[0], StringComparison.OrdinalIgnoreCase));

    /// <summary>The name a plate shows: a minion's or an enemy's whole name; a wizard of the own side's first name alone, unless that first word is an article or a title or the name has a subtitle after a comma.</summary>
    public static string Shown(string name, bool isMinion, bool isEnemy = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (isMinion || isEnemy) return name;
        string first = name.Split(' ')[0];
        return name.Contains(',') || Array.Exists(Titles, t => string.Equals(t, first, StringComparison.OrdinalIgnoreCase)) ? name : first;
    }

    /// <summary>How wide a text is in capitals <paramref name="height"/> high. A name in another alphabet is guessed at (it is drawn in a font).</summary>
    public static double Width(string text, double height) =>
        (Letters.CanWrite(text) ? Letters.Set(text).Width : text.Length * 7.0) * height / 10;

    /// <summary>The room a name has on a plate <paramref name="plateWidth"/> wide that is drawn <paramref name="size"/> (1 = full), in the units of the plate (74 high).</summary>
    public static double Room(double plateWidth, double size) => plateWidth / size - 4 - 66 - 8;

    /// <summary>The lines a name is drawn in: one when it fits in <paramref name="room"/> at the floor, else up to three at <see cref="Wrapped"/>, broken at a comma first and then
    /// at the spaces. A fourth line would be too much: the rest is left on the last line, which is then shrunk to fit.</summary>
    public static IReadOnlyList<string> Lines(string name, double room)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (room <= 0 || Width(name, Floor) <= room) return new[] { name };
        var lines = new List<string>();
        var parts = name.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string text = i < parts.Length - 1 ? parts[i] + "," : parts[i];
            string line = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && Width(line + " " + word, Wrapped) > room) { lines.Add(line); line = word; }
                else line = line.Length == 0 ? word : line + " " + word;
            }
            if (line.Length > 0) lines.Add(line);
        }
        while (lines.Count > MostLines) { lines[MostLines - 1] += " " + lines[MostLines]; lines.RemoveAt(MostLines); }
        return lines;
    }

    /// <summary>How much taller than 74 the plate is for a name of this many lines: the health line moves down by it. 0 for one line.</summary>
    public static double Extra(int lines) => lines <= 1 ? 0 : (lines - 1) * Pitch - 3.5;

    /// <summary>How much taller the plate itself gets. With the pips on the upper edge (the other side) there is room left under the health, and two lines of a name go there without a taller
    /// plate: in the wide circle 16 plates would else push the ring and the figures together.</summary>
    public static double Taller(int lines, bool pipsOnTop) => pipsOnTop ? Math.Max(0, Extra(lines) - Extra(2)) : Extra(lines);
}
