using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>
/// One effect of a card, as words and as parts. <see cref="Text"/> is what the 2D card prints; the other members are what
/// the 3D card draws icons from.
/// </summary>
/// <param name="Icon">The picture for this line.</param>
/// <param name="Text">The line in plain words, e.g. "+35% to the next Fire hit".</param>
/// <param name="Amount">Damage or healing: the low end of a range, or the fixed number. Null for other effects.</param>
/// <param name="AmountMax">The high end of a damage range; the same as <paramref name="Amount"/> when it is fixed.</param>
/// <param name="Percent">A fraction with its sign as the player reads it: +0.35 blade, -0.8 shield. Null when there is none.</param>
/// <param name="Rounds">Rounds an over-time effect or aura lasts. Null otherwise.</param>
/// <param name="Schools">School ids this part belongs to (the spell's school for damage). Empty = any.</param>
/// <param name="OnCaster">True when the effect lands on the caster ("then on you"), not on the target.</param>
/// <param name="Count">How many it covers: 2 for "Removes 2 blades" or two merged wards, otherwise 1.</param>
public sealed record CardLine(
    IconKind Icon, string Text, int? Amount, int? AmountMax, double? Percent, int? Rounds,
    IReadOnlyList<string> Schools, bool OnCaster, int Count);

/// <summary>Everything a card shows, as words and as parts.</summary>
/// <param name="Title">The card's name.</param>
/// <param name="SchoolId">The card's school id.</param>
/// <param name="PipCost">Pips to cast it, besides <see cref="SchoolPips"/>.</param>
/// <param name="Kind">"Attack on one enemy", "Blade on you or a teammate".</param>
/// <param name="KindIcon">The picture for the kind.</param>
/// <param name="Lines">One line per effect, in order; what lands on the caster comes last.</param>
/// <param name="AccuracyPercent">0 to 100.</param>
/// <param name="Accuracy">"100% accuracy".</param>
/// <param name="AllowedInPvE">Whether it may be used in PvE.</param>
/// <param name="AllowedInPvP">Whether it may be used in PvP.</param>
/// <param name="PvPLevel">The wizard level needed in PvP, or null for any.</param>
/// <param name="Where">"PvP at any level", "PvP from level 10", "Not allowed in PvP".</param>
/// <param name="MaxCopies">The most copies a deck may hold, or null.</param>
/// <param name="CopyLimit">"One per deck" when the limit is one, "At most 2 per deck" for more, null with no limit.</param>
/// <param name="IsTreasure">True for a treasure card.</param>
/// <param name="TreasureLabel">"Treasure card" for a treasure card, otherwise null.</param>
/// <param name="IsX">It takes every pip there is and works once for each; show an X instead of <paramref name="PipCost"/>.</param>
public sealed record CardInfo(
    string Title,
    string SchoolId,
    int PipCost,
    string Kind,
    IconKind KindIcon,
    IReadOnlyList<CardLine> Lines,
    int AccuracyPercent,
    string Accuracy,
    bool AllowedInPvE,
    bool AllowedInPvP,
    int? PvPLevel,
    string Where,
    int? MaxCopies,
    string? CopyLimit,
    bool IsTreasure,
    string? TreasureLabel,
    bool IsX)
{
    /// <summary>The number on the card, or the X.</summary>
    public string Cost => IsX ? "X" : PipCost.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The school of every school pip it asks for on top.</summary>
    public IReadOnlyList<string> SchoolPips { get; init; } = Array.Empty<string>();

    /// <summary>The shadow pips it asks for on top.</summary>
    public int ShadowPips { get; init; }

    /// <summary>"A" for the card that has other versions, "B" and "C" for those. Null = there are none.</summary>
    public string? Version { get; init; }

    /// <summary>"Fire wizards make it out of Flint Flick and Glacier Ram", or null for a card that is not made out of others.</summary>
    public string? MadeOf { get; init; }

    /// <summary>"costs 3 pips", "costs 3 pips and 1 Fire pip".</summary>
    public string CostWords
    {
        get
        {
            string shadow = $"{ShadowPips} shadow {Plural(ShadowPips, "pip", "pips")}";
            if (IsX) return $"takes all your pips{(ShadowPips > 0 ? " and " + shadow : "")}";
            var parts = SchoolPips.GroupBy(s => s).Select(g => $"{g.Count()} {School(g.Key)} {Plural(g.Count(), "pip", "pips")}").ToList();
            if (ShadowPips > 0) parts.Add(shadow);
            if (PipCost > 0 || parts.Count == 0) parts.Insert(0, PipCost == 0 ? "no pips" : $"{PipCost} {Plural(PipCost, "pip", "pips")}");
            return $"costs {JoinList(parts, "and")}";
        }
    }
}

/// <summary>Card words. Pure: the same spell always gives the same text. The wording follows docs/cards-preview.html.</summary>
public static class CardText
{
    public static CardInfo For(Spell spell, bool isTreasure = false)
    {
        ArgumentNullException.ThrowIfNull(spell);
        if (spell.Shares.Count > 0) return ForEach(spell, isTreasure);

        var (word, icon) = Category(spell);
        if (spell.Effects.Any(e => e is SacrificeEffect)) (word, icon) = ("Sacrifice", IconKind.Minion);
        else if (icon != IconKind.Damage && spell.Effects.All(e => e is TradeEffect { ToCaster: true })) (word, icon) = ("Removal", IconKind.Dispel);
        bool form = spell.Effects.Concat(spell.CasterEffects).Any(e => e is AuraEffect { IsForm: true });
        if (form) (word, icon) = ("Shadow form", IconKind.Shadow);
        var lines = new List<CardLine>();
        foreach (var self in spell.SelfHits)
            lines.Add(new(IconKind.Damage, $"Hits you first for {self.Min}{(self.IsRange ? EnDash + self.Max : "")} {(self.School is null || self.School == spell.SchoolId ? "" : School(self.School) + " ")}damage", self.Min, self.Max, null, null,
                new[] { spell.DamageSchool(self)! }, true, 1));
        foreach (var part in spell.Also.Where(p => p.First)) AddLines(lines, part.Effects, spell, part.Mode, also: true, first: true);
        if (spell.Better is not null && spell.Effects.Count > 1 && spell.Effects.All(e => e is DamageEffect { Or.Count: 0, DrainPercent: 0 }))
            lines.Add(First(spell.Effects, spell, spell.Mode) with { Text = Words(spell.Effects, spell, spell.Mode) });
        else AddLines(lines, spell.Effects, spell, spell.Mode);
        foreach (var part in spell.Also.Where(p => !p.First)) AddLines(lines, part.Effects, spell, part.Mode, also: true);
        AddLines(lines, spell.CasterEffects, spell, TargetMode.Self, onCaster: true);
        if (spell.Better is { } better) lines.Add(Stronger(better, spell));
        if (spell.UsedUp) lines.Add(new(IconKind.Reshuffle, OnceOnly, null, null, null, null, Array.Empty<string>(), false, 1));
        foreach (string added in FromEnchant(spell)) lines.Add(new(IconKind.Enchant, added, null, null, null, null, Array.Empty<string>(), false, 1));

        int accuracy = (int)Math.Round(spell.Accuracy * 100.0, MidpointRounding.AwayFromZero);
        return new CardInfo(
            spell.Name, spell.SchoolId, spell.PipCost, $"{word} {(form && spell.Mode == TargetMode.SingleEnemy ? "with one enemy" : icon == IconKind.Global ? "for everyone" : icon == IconKind.Enchant ? "for a card in your hand" : word == "Sacrifice" ? "of your minion" : TargetPhrase(spell.Mode))}", icon, lines,
            accuracy, $"{accuracy}% accuracy",
            spell.AllowedInPvE, spell.AllowedInPvP, spell.PvPLevel, Where(spell),
            spell.MaxCopies, CopyLimit(spell.MaxCopies),
            isTreasure, isTreasure ? "Treasure card" : null, spell.IsX)
        {
            SchoolPips = spell.SchoolPips, ShadowPips = spell.ShadowPips,
            Version = spell.Letter,
            MadeOf = spell.Fusion is { } f ? $"{School(f.School)} wizards make it out of {f.NameA} and {f.NameB}" : null,
        };
    }

    /// <summary>A card on picked enemies, with the numbers for one to four of them.</summary>
    private static CardInfo ForEach(Spell spell, bool isTreasure)
    {
        var all = Enumerable.Range(1, spell.Shares.Count + 1).Select(n => For(spell.ForEnemies(n), isTreasure)).ToArray();
        // "(75 each)" would be one number too many.
        string[] Texts(CardInfo c) => c.Lines.Select(l => System.Text.RegularExpressions.Regex.Replace(l.Text, @"(?<=rounds) \([^)]*\)", "")).ToArray();
        var texts = all.Select(Texts).ToArray();
        // From how many on they come as two is different for each number of enemies, and for some they never do.
        if (texts.Any(t => t.Any(l => l.Contains(AsTwo, StringComparison.Ordinal))) && texts.Any(t => t.Any(l => l.EndsWith(AsOne, StringComparison.Ordinal))))
            texts = texts.Select(t => t.Select(l => System.Text.RegularExpressions.Regex.Replace(l, $"{AsOne}({AsTwo}.*)?$", $"{AsOne}, or as two when there are many")).ToArray()).ToArray();
        var (groups, always) = Together(texts, l => Alone.Any(a => l.StartsWith(a, StringComparison.Ordinal)), _ => 1);
        string who = spell.Mode == TargetMode.SelectedAllies ? "friend" : "enemy";
        var lines = new List<CardLine>();
        foreach (var g in groups)
            for (int i = 0; i < g.Lines.Count; i++)
                lines.Add(all[g.For[0] - 1].Lines[i] with
                {
                    Text = groups.Count == 1 || i > 0 ? g.Lines[i] : $"{ForHowMany(g.For)}: {LowerFirst(g.Lines[i])}",
                });
        for (int i = 0; i < always.Count; i++) lines.Add(all[0].Lines[all[0].Lines.Count - always.Count + i] with { Text = always[i] });
        if (groups.Count == 1 || always.Any(l => l.Contains('/'))) lines.Add(new(IconKind.Damage, $"The first number is for one {who}, the others are for each of two, three, and four", null, null, null, null, Array.Empty<string>(), false, 1));
        // A used copy is gone however many it was cast on, so that is said once.
        return all[0] with { Lines = lines.Where(l => l.Text != OnceOnly).Concat(lines.Where(l => l.Text == OnceOnly).Take(1)).ToList() };

        static string Number(int n) => n switch { 1 => "one", 2 => "two", 3 => "three", _ => "four" };
        string ForHowMany(IReadOnlyList<int> some)
        {
            string several = JoinList(some.Where(n => n > 1).Select(Number).ToArray(), "or");
            return some[0] > 1 ? $"For each of {several}" : several.Length == 0 ? $"For one {who}" : $"For one {who}, or for each of {several}";
        }
    }

    private const string AsOne = ". They come as one", AsTwo = ", from ";

    /// <summary>How a line starts that can be read without the one before it.</summary>
    private static readonly string[] Alone = { "Then on you: ", "Removes ", "If ", "Instead, ", "Shadow pact: ", OnceOnly };

    /// <summary>What the enchant on a card did that its other lines do not say.</summary>
    private static IEnumerable<string> FromEnchant(Spell spell)
    {
        if (spell.IsX && spell.Enchant is { Damage: > 0 } e) yield return $"+{e.Damage} damage, once";
        if (spell.Pierce > 0) yield return $"Goes through {Percent(spell.Pierce)} more of shields and resist";
        if (spell.Protects != Protection.None) yield return "The first removal only takes its protection";
        if (spell.Cloaks) yield return "The other side cannot see what it is";
        if (spell.Delay != Delay.None) yield return $"Comes next turn, {When(spell.Delay)} your card of that turn";
    }

    private const string OnceOnly = "Each copy works once per duel";

    internal static string When(Delay delay) => delay == Delay.Before ? "before" : "after";

    /// <summary>Where an enchant goes and what it does there.</summary>
    private static string OnWhat(EnchantEffect e) => e switch
    {
        { Into: { } into } => $"Put it on {e.FromName}: it becomes {into.Name}, a {School(into.SchoolId)} card",
        { Damage: > 0 } => $"Put it on an attack: +{e.Damage} damage, shared by all its hits",
        { Healing: > 0 } => $"Put it on a heal: +{e.Healing} healing, shared by all its heals",
        { Accuracy: > 0 } or { Pierce: > 0 } => $"Put it on a card that can fizzle: {JoinList(new[] { (e.Accuracy, "accuracy"), (e.Pierce, "pierce") }.Where(p => p.Item1 > 0).Select(p => $"{Signed(p.Item1)} {p.Item2}").ToArray())}",
        { Blade: > 0 } => $"Put it on a blade: {Signed(e.Blade)} for each blade",
        { Trap: > 0 } => $"Put it on a trap: {Signed(e.Trap)} for each trap",
        { Shield: > 0 } => $"Put it on a shield: {Signed(-e.Shield)} for each shield",
        { Protects: Protection.Helpful } => "Put it on a card that gives a blade, a shield or the like: the first removal only takes its protection",
        { Protects: Protection.Harmful } => "Put it on a card that leaves a trap, a weakness or the like: the first removal only takes its protection",
        { Cloaks: true } => "Put it on a blade, a trap or the like: the other side cannot see what it is",
        _ => $"Put it on any card: it costs {e.MorePips} more {Plural(e.MorePips, "pip", "pips")} now and comes next turn, {When(e.Delay)} your card of that turn",
    };

    /// <summary>Only the effect lines as plain text, in order.</summary>
    public static IReadOnlyList<string> LineTexts(Spell spell) => For(spell).Lines.Select(l => l.Text).ToArray();

    // ---- the kind line ----

    private static (string Word, IconKind Icon) Category(Spell spell)
    {
        var all = spell.Effects.SelectMany(Spell.Unfold).Where(e => e is not (TradeEffect or OneOfEffect or CasterSchoolEffect)).ToArray();
        if (spell.AllEffects.Any(e => e is DamageEffect or DotEffect)) return ("Attack", IconKind.Damage);
        if (all.Any(e => e is HealEffect or HotEffect)) return ("Heal", IconKind.Heal);
        if (all.Length == 0) return ("Removal", IconKind.Dispel);
        return (all.FirstOrDefault(e => e is not LoseHealthEffect) ?? all[0]) switch
        {
            BladeEffect => ("Blade", IconKind.Blade),
            WeaknessEffect => ("Weakness", IconKind.Weakness),
            ShieldEffect => ("Shield", IconKind.Shield),
            TrapEffect => ("Trap", IconKind.Trap),
            CharmEffect => ("Charm", IconKind.Charm),
            AuraEffect or AuraStepEffect => ("Aura", IconKind.Aura),
            GlobalEffect => ("Global", IconKind.Global),
            StunBlockEffect => ("Stun block", IconKind.StunBlock),
            DispelEffect => ("Removal", IconKind.Dispel),
            StunEffect => ("Stun", IconKind.Stun),
            ReshuffleEffect => ("Reshuffle", IconKind.Reshuffle),
            PrismEffect => ("Prism", IconKind.Prism),
            AbsorbEffect => ("Absorb", IconKind.Absorb),
            CounterEffect => ("Dispel", IconKind.Counter),
            DetonateEffect => ("Detonation", IconKind.DamageOverTime),
            StealEffect => ("Steal", IconKind.Dispel),
            SwapEffect => ("Swap", IconKind.Dispel),
            ActivateEffect => ("Heal", IconKind.Heal),
            PushEffect or CleanseEffect or ShortenEffect => ("Removal", IconKind.Dispel),
            PipsEffect => ("Pips", IconKind.Pips),
            LengthenEffect { Heal: true } => ("Heal", IconKind.Heal),
            LengthenEffect => ("Burn", IconKind.DamageOverTime),
            OpenBladesEffect => ("Blade", IconKind.Blade),
            HealWardEffect => ("Heal ward", IconKind.Charm),
            LoseHealthEffect => ("Attack", IconKind.Damage),
            EnchantEffect => ("Enchant", IconKind.Enchant),
            SummonEffect or RestartMinionEffect or BorrowEffect or SwapAllEffect or SacrificeEffect => ("Minion", IconKind.Minion),
            SpikeEffect => ("Spike", IconKind.Spike),
            PactEffect => ("Shadow pact", IconKind.Shadow),
            ThreatEffect t => t.Rounds > 0 ? ("Taunt", IconKind.Taunt) : ("Pacify", IconKind.Pacify),
            BeguileEffect => ("Beguile", IconKind.Beguile),
            ConfuseEffect => ("Confusion", IconKind.Beguile),
            GuardianEffect => ("Guardian", IconKind.Guardian),
            AbsorbToBladeEffect => ("Blade", IconKind.Blade),
            ShapeEffect or RandomShapeEffect => ("Polymorph", IconKind.Polymorph),
            GiveCardEffect => ("Card", IconKind.Reshuffle),
            LosePipsEffect => ("Pips", IconKind.Pips),
            BreakShapeEffect => ("Polymorph", IconKind.Polymorph),
            var other => throw new NotSupportedException($"No card text for {other.GetType().Name}."),
        };
    }

    private static string TargetPhrase(TargetMode mode) => mode switch
    {
        TargetMode.SingleEnemy => "on one enemy",
        TargetMode.AllEnemies => "on every enemy",
        TargetMode.SelfOrAlly => "on you or a teammate",
        TargetMode.Self => "on yourself",
        TargetMode.AllAllies => "on your whole team",
        TargetMode.OwnMinion => "on your minion",
        TargetMode.EnemyMinion => "on an enemy minion",
        TargetMode.SelectedEnemies => "on 1 to 4 enemies you pick",
        TargetMode.SelectedAllies => "on 1 to 4 friends you pick, you too",
        TargetMode.OtherAlly => "on a teammate, not you",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    // ---- where it may be used, limits ----

    private static string Where(Spell s)
    {
        string level = s.PvPLevel is { } n ? $"from level {n}" : "at any level";
        return (s.AllowedInPvE, s.AllowedInPvP) switch
        {
            (true, true) => $"PvP {level}",
            (true, false) => "Not allowed in PvP",
            (false, true) => $"PvP only, {level}",
            (false, false) => "Not allowed in duels",
        };
    }

    private static string? CopyLimit(int? max) => max switch
    {
        null => null,
        1 => "One per deck",
        var n => $"At most {n} per deck",
    };

    // ---- effect lines ----

    private static void AddLines(List<CardLine> lines, IReadOnlyList<SpellEffect> effects, Spell spell, TargetMode mode,
        bool onCaster = false, bool also = false, bool first = false)
    {
        bool enemies = mode is TargetMode.SingleEnemy or TargetMode.AllEnemies or TargetMode.EnemyMinion or TargetMode.SelectedEnemies;
        string prefix = onCaster ? "Then on you: " : !also ? "" : enemies ? "Every enemy: " : "Your whole team: ";
        if (first) prefix = "First " + LowerFirst(prefix);
        string Say(string text) => prefix.Length > 0 ? prefix + LowerFirst(text) : text;
        string perPip = spell.IsX ? " for each pip" : "";
        // Each hit names its school as soon as one differs from the card's.
        bool named = spell.AllEffects.Concat(spell.Better?.Effects ?? Array.Empty<SpellEffect>()).Any(e => spell.DamageSchool(e) is { } s && s != spell.SchoolId);
        string you = onCaster || mode == TargetMode.Self ? "you" : "them";
        string Damage(SpellEffect e) => e is DamageEffect { School: Spell.RandomSchool } ? "damage of a random school" : spell.DamageSchool(e) == Spell.CasterSchool ? "damage of your school" : named ? $"{School(spell.DamageSchool(e)!)} damage" : "damage";

        for (int i = 0; i < effects.Count;)
        {
            var effect = effects[i];
            int run = RunLength(effects, i);

            switch (effect)
            {
                case BladeEffect or WeaknessEffect or ShieldEffect or TrapEffect or CharmEffect:
                    if (run >= 2)
                    {
                        lines.Add(Merged(effects, i, run, onCaster, Say));
                        i += run;
                        continue;
                    }
                    lines.Add(Ward(effect, enemies, onCaster, t => Say(t + perPip)));
                    break;

                case DamageEffect { Or.Count: > 0 } d:
                    lines.Add(new(IconKind.Damage, Say($"One of these: {JoinList(d.Or.Prepend(d).Select(o => $"{Number(o)} {School(spell.DamageSchool(o)!)}").ToArray(), "or")} damage"),
                        d.Min, d.Max, null, null, d.Or.Prepend(d).Select(o => spell.DamageSchool(o)!).Distinct().ToArray(), onCaster, 1));
                    break;

                case DamageEffect { Backfires: > 0 } d:
                {
                    int same = effects.Skip(i).TakeWhile(e => e is DamageEffect next && next == d).Count();
                    lines.Add(new(IconKind.Damage, Say($"{(same > 1 ? $"{same} {Times} " : "")}{Number(d)} {Damage(d)}. {(same > 1 ? "Each hit" : "It")} has a {Percent(d.Backfires)} chance to strike you instead"),
                        d.Min, d.Max, null, null, new[] { spell.DamageSchool(d)! }, onCaster, same));
                    i += same;
                    continue;
                }

                case DamageEffect d:
                {
                    string number = Number(d);
                    string drain = d.DrainPercent > 0 ? $", heals you for {Percent(d.DrainPercent)} of it" : "";
                    lines.Add(new(IconKind.Damage, Say($"{number} {Damage(d)}{(d.PerTargetPip ? " for each pip they have" : perPip)}{drain}"), d.Min, d.Max, null, null,
                        new[] { spell.DamageSchool(d)! }, onCaster, 1));
                    break;
                }

                case DotEffect dot:
                {
                    // Two equal burns on one card (Wickwyrm) are one line with a count, not the same line twice.
                    int same = 1;
                    while (i + same < effects.Count && effects[i + same] is DotEffect next && next == dot) same++;
                    string one = dot.AtEnd ? $"{dot.Total} {Damage(dot)}{perPip} after {dot.Ticks} {Plural(dot.Ticks, "round", "rounds")}, all at once"
                        : $"{dot.Total} {Damage(dot)}{perPip} over {dot.Ticks} {Plural(dot.Ticks, "round", "rounds")} ({Each(dot.Total, dot.Ticks, dot.PerTick)})";
                    lines.Add(new(IconKind.DamageOverTime, Say(same == 1 ? one : $"{same} {Times} {one}"),
                        dot.PerTick, dot.PerTick, null, dot.Ticks, new[] { spell.DamageSchool(dot)! }, onCaster, same));
                    i += same;
                    continue;
                }

                case HealEffect h:
                    lines.Add(new(IconKind.Heal, Say($"Heals {h.Amount}{perPip}"), h.Amount, h.Amount, null, null,
                        Array.Empty<string>(), onCaster, 1));
                    break;

                case HotEffect hot:
                {
                    int same = 1;
                    while (i + same < effects.Count && effects[i + same] is HotEffect next && next == hot) same++;
                    string one = $"{hot.Total}{perPip} over {hot.Ticks} {Plural(hot.Ticks, "round", "rounds")} ({Each(hot.Total, hot.Ticks, hot.PerTick)})";
                    if (same > 1) one = $"{same} {Times} {one}";
                    // "Your whole team: heals 75", then "and 270 over 3 rounds (90 each)": whom it heals is not said twice.
                    bool goesOn = prefix.Length > 0 && i > 0 && effects[i - 1] is HealEffect;
                    lines.Add(new(IconKind.HealOverTime, goesOn ? $"and {one}" : Say($"Heals {one}"),
                        hot.PerTick, hot.PerTick, null, hot.Ticks, Array.Empty<string>(), onCaster, same));
                    i += same;
                    continue;
                }

                case AuraEffect a:
                    lines.Add(Aura(a, onCaster, Say));
                    break;

                case AuraStepEffect up:
                    foreach (var next in up.Steps)
                        lines.Add(Aura(next, onCaster, text => Say($"If {(you == "you" ? "your" : "their")} aura is at step {next.Step - 1}, it goes up: {text}")));
                    break;

                case CasterSchoolEffect by:
                    foreach (var (schools, mine) in BySchool(by, e => Words(e, spell, mode)))
                        lines.Add(First(mine, spell, mode) with { Text = Say($"If your school is {JoinList(Schools(schools), "or")}: {Words(mine, spell, mode)}"), OnCaster = onCaster });
                    break;

                case PrismEffect p:
                    lines.Add(new(IconKind.Prism, Say($"Turns the next {School(p.From)} hit {(p.IsCharm ? "you cast" : "they take")} into {(p.To == Spell.RandomSchool ? "a random school" : School(p.To))}"),
                        null, null, null, null, new[] { p.From }, onCaster, 1));
                    break;

                case AbsorbEffect a:
                    lines.Add(new(IconKind.Absorb, Say($"Absorbs the next {(run == 1 ? "" : $"{run} {Times} ")}{a.Amount} damage{perPip}"), a.Amount, a.Amount, null, null, Array.Empty<string>(), onCaster, run));
                    i += run;
                    continue;

                case CounterEffect:
                {
                    var stopped = effects.Skip(i).TakeWhile(e => e is CounterEffect).Select(e => ((CounterEffect)e).School).ToArray();
                    string which = stopped.Length > 1 && stopped.All(s => s == stopped[0]) ? $"next {stopped.Length} {School(stopped[0])} spells"
                        : stopped.Length == 1 ? $"next {School(stopped[0])} spell" : $"next spell of each: {JoinList(Schools(stopped), "and")}";
                    lines.Add(new(IconKind.Counter, Say($"Stops their {which}. {(which.EndsWith("spells", StringComparison.Ordinal) ? "Their" : "Its")} pips are lost"), null, null, null, null, stopped, onCaster, stopped.Length));
                    i += stopped.Length;
                    continue;
                }

                case DetonateEffect d:
                    lines.Add(new(IconKind.DamageOverTime, Say($"Sets off {(d.Count >= All ? "all " : d.Count == 1 ? "the newest " : $"the newest {d.Count} ")}damage over time: {(d.Percent == 1.0 ? "what" : $"{Percent(d.Percent)} of what")} is left of it hits at once"),
                        null, null, null, null, Array.Empty<string>(), onCaster, d.Count));
                    break;

                case ActivateEffect a:
                    lines.Add(Handed(IconKind.HealOverTime, $"Sets off the newest {(a.Count == 1 ? "" : $"{a.Count} ")}{Plural(a.Count, "heal", "heals")} over time: {(a.Percent == 1.0 ? "what" : $"{Percent(a.Percent)} of what")} is left of it heals at once", a.Count));
                    break;

                case SwapEffect s:
                    lines.Add(Handed(IconKind.Dispel, s.Count == 1 ? $"You and they swap your newest {Name(s.What).One.Replace("a ", "", StringComparison.Ordinal)}" : $"You and they swap your newest {s.Count} {Name(s.What).Many}", s.Count));
                    break;

                case StealEffect s:
                    lines.Add(Handed(s.What == Hanging.Pip ? IconKind.Pips : IconKind.Dispel, $"Steals {Things(s.What, s.Count, helpful: true)}{(s.Longer > 0 ? $" and makes {(s.Count == 1 ? "it" : "each")} {s.Longer} {Plural(s.Longer, "round", "rounds")} longer" : "")}", s.Count));
                    break;

                case PushEffect p:
                    lines.Add(Handed(IconKind.Dispel, $"Hands them {(p.Count == 1 ? "your newest " : "your newest " + p.Count + " ")}{Things(p.What, p.Count, helpful: false, number: false)}{(p.School is null ? "" : $", turned to {School(p.School)}")}", p.Count));
                    break;

                case CleanseEffect c:
                    lines.Add(Handed(IconKind.Dispel, $"Removes {Things(c.What, c.Count, helpful: false)}", c.Count));
                    break;

                case ShortenEffect s:
                    lines.Add(Handed(IconKind.Dispel, $"Damage over time ends {s.Rounds} {Plural(s.Rounds, "round", "rounds")} earlier", 1));
                    break;

                case PipsEffect p:
                    lines.Add(Handed(IconKind.Pips, $"{(p.Count > 0 ? "Gives" : "Destroys")} {Pips(p)}", Math.Abs(p.Count)));
                    break;

                case HealWardEffect w:
                    lines.Add(new(IconKind.Charm, Say($"{Signed(w.Percent)} to the next heal {(enemies ? "they get" : onCaster ? "you get" : "received")}"), null, null, w.Percent, null, Array.Empty<string>(), onCaster, 1));
                    break;

                case LengthenEffect l:
                    lines.Add(Handed(l.Heal ? IconKind.HealOverTime : IconKind.DamageOverTime,
                        $"Adds {l.Rounds} {Plural(l.Rounds, "round", "rounds")} to {(l.Count >= All ? "all " : l.Count == 1 ? "the newest " : $"the newest {l.Count} ")}{(l.Count >= All && onCaster ? "your " : "")}{Things(Hanging.OverTime, l.Count, helpful: l.Heal, number: false)}", l.Count));
                    break;

                case OpenBladesEffect o:
                    string not = !o.OtherSchoolOnly ? "" : $" that {(o.Count == 1 ? "is" : "are")} not for {School(spell.SchoolId)} hits";
                    lines.Add(Handed(IconKind.Blade, $"The newest {(o.Count == 1 ? $"blade{not} counts" : $"{o.Count} blades{not} count")} for any school{(o.Strength == 1.0 ? "" : $", at {Percent(o.Strength)} of {(o.Count == 1 ? "its" : "their")} strength")}", o.Count));
                    break;

                case LoseHealthEffect l:
                    lines.Add(new(IconKind.Damage, onCaster || mode == TargetMode.Self ? $"You lose {Percent(l.Percent)} of your whole health" : Say($"Takes {Percent(l.Percent)} of all the health they can have"),
                        null, null, -l.Percent, null, Array.Empty<string>(), onCaster, 1));
                    break;

                case SummonEffect { Kinds: [var kind] }:
                    lines.Add(Handed(IconKind.Minion, $"Brings {MinionText.Who(kind)}. Its health goes by your level: {kind.HealthAt(100)} at level 100", 1));
                    lines.Add(new(IconKind.Minion, $"It casts {MinionText.InOneLine(kind)}, then it leaves", null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    break;

                case SummonEffect { Upgrades: true } s:
                    for (int k = 0; k < 2; k++)
                    {
                        lines.Add(Handed(IconKind.Minion, $"{(k == 0 ? "Brings" : "Instead, if you have a minion, brings")} {MinionText.Who(s.Kinds[k])}. {s.Kinds[k].HealthAt(100)} health at level 100", 1));
                        lines.Add(new(IconKind.Minion, $"It casts {MinionText.InOneLine(s.Kinds[k])}, then it leaves", null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    }
                    break;

                case SummonEffect s:
                    for (int k = 0; k < s.Kinds.Count; k++) lines.Add(Handed(IconKind.Minion, $"{k + 1} {Plural(k + 1, "pip", "pips")}: brings {MinionText.Who(s.Kinds[k])}", 1));
                    lines.Add(new(IconKind.Minion, $"Its health goes by your level: {s.Kinds[0].HealthAt(100) / s.Kinds[0].Rank} for each rank at level 100", null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    break;

                case SacrificeEffect: lines.Add(Handed(IconKind.Minion, "Your minion is gone", 1)); break;
                case RestartMinionEffect: lines.Add(Handed(IconKind.Minion, "Your minion starts its list of spells again", 1)); break;
                case BorrowEffect b: lines.Add(Handed(IconKind.Minion, $"It helps you for its next {b.Turns} {Plural(b.Turns, "turn", "turns")}", 1)); break;
                case SwapAllEffect: lines.Add(Handed(IconKind.Minion, "You trade all blades, weaknesses, shields, traps and things over time", 1)); break;

                case SpikeEffect k:
                    lines.Add(new(IconKind.Spike, Say($"{Signed(k.Percent)} armor pierce for the next {Of(k.Schools ?? Array.Empty<string>(), "hit")}{(enemies ? " they take" : onCaster ? " you take" : " taken")}"),
                        null, null, k.Percent, null, k.Schools ?? Array.Empty<string>(), onCaster, 1));
                    break;

                case OneOfEffect o when o.Of.All(e => e is SummonEffect):
                    lines.Add(new(IconKind.Minion, Say($"One of these: brings {JoinList(o.Of.Select(e => MinionText.Who(((SummonEffect)e).Kinds[0])).ToArray(), "or")}"), null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    break;

                case OneOfEffect o when o.Of.All(e => e is HotEffect h && h.Each == ((HotEffect)o.Of[0]).Each):
                    lines.Add(First(o.Of, spell, mode) with
                    {
                        Text = Say($"Heals {((HotEffect)o.Of[0]).Each} a round for {JoinList(o.Of.Select(e => $"{((HotEffect)e).Ticks}").ToArray(), "or")} rounds"), OnCaster = onCaster,
                    });
                    break;

                case OneOfEffect o:
                {
                    var parts = o.Of.Select(e => Words(new[] { e }, spell, mode)).ToArray();
                    // "+15% to the next hit, +20% to the next hit": the part they share is said once.
                    var heads = parts.Select(t => t.Split(' ', 2)).ToArray();
                    string said = heads.All(h => h.Length == 2 && h[1] == heads[0][1]) ? $"{JoinList(heads.Select(h => h[0]).ToArray(), "or")} {heads[0][1]}" : JoinList(parts, "or");
                    int same = effects.Skip(i).TakeWhile(e => e is OneOfEffect next && next.Of.Select(x => Words(new[] { x }, spell, mode)).SequenceEqual(parts)).Count();
                    lines.Add(First(o.Of, spell, mode) with { Text = Say($"{(same == 1 ? "One" : $"{same} {Times} one")} of these: {said}"), OnCaster = onCaster });
                    i += same;
                    continue;
                }

                case TradeEffect { Needs.Count: 0, ToCaster: false } t:          // several things together, as one way of a "one of these"
                    lines.Add(First(t.Then, spell, mode) with { Text = Say(Words(t.Then, spell, mode)) });
                    break;

                case TradeEffect { Needs.Count: 0 } t:
                    lines.Add(First(t.Then, spell, TargetMode.Self) with { Text = Say($"{Words(t.Then, spell, TargetMode.Self)} on you"), OnCaster = true });
                    break;

                case TradeEffect { Then.Count: 0 } t:
                    bool yours = t.Needs[0].OnCaster || mode == TargetMode.Self;
                    lines.Add(new(IconKind.Dispel, Say($"Removes {(t.Times == 1 ? "one" : $"up to {t.Times}")} of {(yours ? "your" : "their")} {Name(t.Needs[0].What).Many}"),
                        null, null, null, null, Array.Empty<string>(), onCaster || yours, t.Times));
                    break;

                case TradeEffect { Then: [SummonEffect s] } t:
                {
                    string price = t.Needs[0].Taking == Taking.Nothing ? $"If {Have(t.Needs, one: false, mode == TargetMode.Self)}" : Takes(t, mode);
                    if (s.Kinds.Count == 1)
                    {
                        lines.Add(new(IconKind.Minion, $"{price}{(t.Needs[0].Taking == Taking.Nothing ? ", it brings" : " and brings")} {MinionText.Who(s.Kinds[0])}. {s.Kinds[0].HealthAt(100)} health at level 100", null, null, null, null, Array.Empty<string>(), true, 1));
                        lines.Add(new(IconKind.Minion, $"It casts {MinionText.InOneLine(s.Kinds[0])}, then it leaves", null, null, null, null, Array.Empty<string>(), true, 1));
                        break;
                    }
                    lines.Add(new(IconKind.Minion, $"{price} and brings one minion for them. Its health goes by your level: {s.Kinds[0].HealthAt(100) / s.Kinds[0].Rank} for each rank at level 100", null, null, null, null, Array.Empty<string>(), true, 1));
                    for (int k = 0; k < s.Kinds.Count; k++) lines.Add(new(IconKind.Minion, $"For {k + 1}: {MinionText.Who(s.Kinds[k])}", null, null, null, null, Array.Empty<string>(), true, 1));
                    break;
                }

                case TradeEffect { Needs: [{ What: Thing.MinionRank, Count: 1 }] } t when mode == TargetMode.EnemyMinion:
                    lines.Add(First(t.Then, spell, TargetMode.Self) with { Text = $"It loses a rank, one share of its health, for good, then on you: {Words(t.Then, spell, TargetMode.Self)}", OnCaster = true });
                    break;

                case TradeEffect t:
                    lines.Add(First(t.Then, spell, t.ToCaster ? TargetMode.Self : mode) with
                    {
                        Text = Say(Asks(t, mode, spell)), OnCaster = onCaster || t.ToCaster,
                    });
                    break;

                case PactEffect p:
                    string goes = p.OnCaster || mode == TargetMode.Self && !onCaster ? $"one of your {Name(p.What).Many}" : $"one of {(mode == TargetMode.SingleEnemy || spell.Mode == TargetMode.SingleEnemy ? "their" : "the first enemy's")} {Name(p.What).Many}";
                    lines.Add(new(IconKind.Shadow, $"Shadow pact: on each of your next {PactPart.Turns} turns {goes} goes. Each time there is none, it costs you {Percent(p.Percent)} of your whole health at the end",
                        null, null, -p.Percent, PactPart.Turns, Array.Empty<string>(), true, 1));
                    break;

                case ThreatEffect t:
                    int last = Math.Abs(t.Rounds);
                    lines.Add(Handed(t.Rounds > 0 ? IconKind.Taunt : IconKind.Pacify, $"Computer wizards and minions {(t.Rounds > 0 ? $"go for {you} first" : $"leave {you} alone")} for {last} {Plural(last, "round", "rounds")}", 1));
                    break;

                case BeguileEffect: lines.Add(Handed(IconKind.Beguile, "Their next spell works for your side", 1)); break;
                case ConfuseEffect c: lines.Add(Handed(IconKind.Beguile, $"{Percent(c.Chance)} chance that their next spell finds somebody else, friend or enemy", 1)); break;
                case GuardianEffect g: lines.Add(Handed(IconKind.Guardian, $"The next time {(you == "you" ? "you are" : "they are")} defeated, {(you == "you" ? "you come" : "they come")} back at once with {Percent(g.Percent)} health", 1)); break;

                case AbsorbToBladeEffect a:
                    lines.Add(Handed(IconKind.Blade, $"Your newest absorb becomes a {School(a.School)} blade: {Signed(a.Share)} for each 100 damage it could still take", 1));
                    break;

                case ShapeEffect { Kind: var shape } s:
                    lines.Add(new(IconKind.Polymorph, $"For {s.Rounds} rounds you are {MinionText.Who(shape)}", shape.MaxHealth, shape.MaxHealth, null, s.Rounds, new[] { shape.SchoolId }, true, 1));
                    if (MinionText.Traits(shape) is { Count: > 0 } traits) lines.Add(new(IconKind.Polymorph, $"It {(traits[0].StartsWith("resists", StringComparison.Ordinal) || traits[0].StartsWith("takes", StringComparison.Ordinal) ? "" : "has ")}{string.Join(", ", traits)}", null, null, null, null, Array.Empty<string>(), true, 1));
                    lines.Add(new(IconKind.Reshuffle, $"It plays its own cards: {MinionText.CardsOf(shape)}", null, null, null, null, Array.Empty<string>(), true, 1));
                    break;

                case GlobalEffect g:
                    var phrases = ModifierText.Phrases(g.Modifiers).Concat(g.HitCap > 0 ? new[] { $"no hit does more than {g.HitCap.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} damage" } : Array.Empty<string>());
                    lines.Add(new(IconKind.Global, $"For everyone: {string.Join(", ", phrases)}, until another global",
                        null, null, g.Modifiers.Count > 0 ? g.Modifiers[0].Percent : null, null, Array.Empty<string>(), false, 1));
                    break;

                case GiveCardEffect give:
                    lines.Add(Handed(IconKind.Reshuffle, $"Puts the card {give.Card?.Name ?? give.SpellId} in {(you == "you" ? "your" : "their")} hand, for one use", 1));
                    break;

                case LosePipsEffect: lines.Add(Handed(IconKind.Pips, $"{(you == "you" ? "You lose" : "They lose")} all pips", 1)); break;

                case BreakShapeEffect: lines.Add(Handed(IconKind.Polymorph, $"Ends {(you == "you" ? "your" : "their")} polymorph: {(you == "you" ? "you are" : "they are")} yourself again", 1)); break;

                case RandomShapeEffect r:
                    lines.Add(Handed(IconKind.Polymorph, $"For {r.Rounds} rounds {(you == "you" ? "you are" : "each of them is")} one of these, by chance: {string.Join(", ", r.Of.Select(k => k.Name))}", 1));
                    break;

                case StunBlockEffect block:
                    lines.Add(new(IconKind.StunBlock, Say(block.Count == 1 ? "Stops the next stun" : $"Stops the next {block.Count} stuns"),
                        null, null, null, null, Array.Empty<string>(), onCaster, block.Count));
                    break;

                case DispelEffect { Reach: not DispelReach.Newest } dispel:
                {
                    string gone = (dispel.Kind, dispel.Reach) switch
                    {
                        (DispelKind.Charm, DispelReach.All) => "all blades, weaknesses and other charms",
                        (DispelKind.Charm, _) => "all blades and other helpful charms",
                        (_, DispelReach.All) => "all shields and traps",
                        _ => "all shields",
                    };
                    lines.Add(new(IconKind.Dispel, Say($"Removes {gone}"), null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    break;
                }

                case DispelEffect dispel:
                {
                    string thing = dispel.Kind == DispelKind.Charm ? "blade" : "shield";
                    string text = run == 1 ? $"Removes a {thing}" : $"Removes {run} {thing}s";
                    lines.Add(new(IconKind.Dispel, Say(text), null, null, null, null, Array.Empty<string>(), onCaster, run));
                    i += run;
                    continue;
                }

                case StunEffect stun:
                    lines.Add(new(IconKind.Stun, Say($"Stuns for {stun.Rounds} {Plural(stun.Rounds, "round", "rounds")} and leaves a stun block"),
                        null, null, null, stun.Rounds,
                        Array.Empty<string>(), onCaster, 1));
                    break;

                case EnchantEffect e:
                    lines.Add(new(IconKind.Enchant, OnWhat(e), null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    if (e.Into is { } into) lines.AddRange(For(into).Lines);
                    break;

                case ReshuffleEffect:
                    lines.Add(new(IconKind.Reshuffle,
                        Say("Puts your used and discarded cards back in your deck. Each copy works once per duel"),
                        null, null, null, null, Array.Empty<string>(), onCaster, 1));
                    break;

                default:
                    throw new NotSupportedException($"No card text for {effect.GetType().Name}.");
            }
            i++;
        }

        CardLine Handed(IconKind icon, string text, int count) => new(icon, Say(text), null, null, null, null, Array.Empty<string>(), onCaster, count);
    }

    /// <summary>The card file has no word for "all of them": it says this many.</summary>
    internal const int All = 99;

    /// <summary>The schools that get the same (the same words), together, in the order the schools have everywhere.</summary>
    internal static IReadOnlyList<(IReadOnlyList<string> Schools, IReadOnlyList<SpellEffect> Effects)> BySchool(CasterSchoolEffect by, Func<IReadOnlyList<SpellEffect>, string> words)
    {
        var groups = new List<(List<string> Schools, IReadOnlyList<SpellEffect> Effects)>();
        foreach (var (school, mine) in by.BySchool.OrderBy(s => Spell.SevenSchools.ToList().IndexOf(s.Key)))
            if (groups.FindIndex(g => words(g.Effects) == words(mine)) is >= 0 and var at) groups[at].Schools.Add(school);
            else groups.Add((new List<string> { school }, mine));
        return groups.Select(g => ((IReadOnlyList<string>)g.Schools, g.Effects)).ToArray();
    }

    // ---- cards that ask for something ----

    /// <summary>The lines of these effects as one phrase: "heals 90 and +30% to the next hit".</summary>
    private static string Words(IReadOnlyList<SpellEffect> effects, Spell spell, TargetMode mode)
    {
        var lines = new List<CardLine>();
        AddLines(lines, effects, spell, mode);
        // "590 Life and 590 Ice damage": what they share is said once.
        const string damage = " damage";
        if (effects.Count > 1 && effects.All(e => e is DamageEffect { Or.Count: 0, DrainPercent: 0 }) && lines.Count == effects.Count)
            return JoinList(lines.Select(l => l.Text[..^damage.Length]).ToArray(), "and") + damage;
        return JoinList(lines.Select(l => LowerFirst(l.Text)).ToArray(), "and");
    }

    private static CardLine First(IReadOnlyList<SpellEffect> effects, Spell spell, TargetMode mode)
    {
        var lines = new List<CardLine>();
        AddLines(lines, effects, spell, mode);
        return lines[0];
    }

    /// <summary>"If they have a shield, removes it: 400 damage", "Removes up to 2 of their shields, for each you get 1 pip".</summary>
    private static string Asks(TradeEffect t, TargetMode mode, Spell spell)
    {
        bool self = mode == TargetMode.Self, mine = t.ToCaster && !self;
        // What comes after "for each", "up to 2" or "removes it".
        string Pay(string comma, string then) => t.Then is [PipsEffect { Count: > 0 } p]
            ? $"{comma} {(t.ToCaster || self ? "you" : "they")} get {Pips(p)}"
            : (mine ? $", {then}on you: " : ": ") + Words(t.Then, spell, t.ToCaster ? TargetMode.Self : mode);
        var first = t.Needs[0];
        if (t is { Needs.Count: 1, Then: [DamageEffect plus] } && spell.AddsToHit(t))      // "395 and 3x Gambit → +140": one hit
            return $"{Takes(t, mode)} first. For each, the hit does {(plus.IsRange ? $"{plus.Min} to {plus.Max}" : plus.Min)} more";
        // What happens to several of them.
        string joined = t.SplitsAt == 0 ? "" : t.Then is [AuraEffect] ? ". The rounds add up" : t.SplitsAt > t.Times ? AsOne : $"{AsOne}{AsTwo}{t.SplitsAt} on as two";
        if (first.What == Thing.MinionRank && first.Taking == Taking.Them) return $"{Takes(t, mode)}{(t.Times > 1 ? ". For each" : "")}{Pay(t.Times > 1 ? "" : ",", "then ")}{joined}";
        if (t.Times > 1 && t.Needs.Count == 1 && first.What != Thing.Health)
        {
            string whose = first.OnCaster || self ? "your" : "their";
            string things = first.Count == 1 ? Name(first.What).Many : $"{first.Count} {Name(first.What).Many}";
            return first.Taking == Taking.Nothing
                ? $"For each {(first.Count == 1 ? "of" : "set of")} {(first.Count == 1 ? $"{whose} {things}" : $"{things} {(whose == "your" ? "you" : "they")} have")}, up to {t.Times}{Pay(",", "")}{joined}"
                : $"Removes up to {t.Times} {(first.Count == 1 ? "of" : "times")} {(first.Count == 1 ? $"{whose} {things}" : $"{things} from {(whose == "your" ? "you" : "them")}")}, for each{Pay("", "")}{joined}";
        }
        string gone = Removes(t.Needs);
        return $"If {Have(t.Needs, one: false, self)}{(gone.Length > 0 ? ", " + gone : "")}{Pay(",", "then ")}";
    }

    /// <summary>What a trade takes: "Removes up to 2 of their traps", "Takes a rank from your minion, one share of its health, for good".</summary>
    private static string Takes(TradeEffect t, TargetMode mode)
    {
        var n = t.Needs[0];
        bool yours = n.OnCaster || mode == TargetMode.Self;
        if (n.What == Thing.MinionRank)
            return $"Takes {(t.Times == 1 ? "a rank" : $"up to {t.Times} ranks")} from {(n.OnEither ? "your minion and then from theirs" : yours ? "your minion" : "their minion")}, {(t.Times == 1 ? "one share" : "a share")} of its health{(t.Times == 1 ? "" : " each")}, for good";
        return $"Removes {(t.Times == 1 ? "one" : $"up to {t.Times}")} of {(yours ? "your" : "their")} {Name(n.What).Many}";
    }

    private static CardLine Stronger(Better better, Spell spell)
    {
        string gone = Removes(better.Needs);
        string then = Words(better.Effects, spell, spell.Mode);
        foreach (var part in better.Also)
        {
            var lines = new List<CardLine>();
            AddLines(lines, part.Effects, spell, part.Mode, also: true);
            then += ", " + string.Join(", ", lines.Select(l => LowerFirst(l.Text)));
        }
        return First(better.Effects, spell, spell.Mode) with
        {
            Text = $"Instead, if {Have(better.Needs, better.One, spell.Mode == TargetMode.Self)}{(gone.Length > 0 ? ", " + gone : "")}: {then}",
        };
    }

    private static string Removes(IReadOnlyList<Need> needs)
    {
        var taken = needs.Where(n => n.Taking != Taking.Nothing).ToList();
        return taken.Count == 0 ? "" : taken.All(n => n.Taking == Taking.All) ? "removes them all" : taken.Count == 1 && taken[0].Count == 1 ? "removes it" : "removes them";
    }

    /// <summary>"they have a blade and a shield", "you have 33% health or less".</summary>
    private static string Have(IReadOnlyList<Need> needs, bool one, bool self)
    {
        string Who(Need n) => n.OnCaster || self ? "you" : "they";
        string What(Need n) => n switch
        {
            { What: Thing.Stun } => "are stunned",
            { What: Thing.MinionRank, Count: 1, AtMost: false } => "have a minion",
            { What: Thing.Health } => $"have {n.Count}% health or {(n.AtMost ? "less" : "more")}",
            { AtMost: true, Count: 0 } => $"have no {Name(n.What).Many}",
            { AtMost: true } => $"have at most {n.Count} {Name(n.What).Many}",
            { Count: 1 } => $"have {Name(n.What).One}",
            _ => $"have {n.Count} {Name(n.What).Many}",
        };
        if (one && needs is [var a, var b] && a.What != Thing.Hanging && What(a) == What(b)) return $"{Who(a)} or {Who(b)} {What(a)}";
        var said = new List<string>();
        for (int i = 0; i < needs.Count; i++)
        {
            if (needs[i].What == Thing.Hanging) { said.Add(OnEverybody(needs[i])); continue; }
            string what = What(needs[i]);
            // "they have a blade and a shield", not "they have a blade and they have a shield".
            if (i > 0 && !one && Who(needs[i]) == Who(needs[i - 1]) && what.StartsWith("have ", StringComparison.Ordinal)) said.Add(what[5..]);
            else said.Add($"{Who(needs[i])} {what}");
        }
        return JoinList(said, one ? "or" : "and");
    }

    /// <summary>A need of what hangs on everybody (<see cref="Thing.Hanging"/>, Mr. Last-Page's pages): "3 Fire blades, weaknesses, shields, traps, damage or heals over time are on
    /// anybody in the duel, counted together". It counts the charms, wards and effects over time of that school on everybody (<c>Standing.OnBoard</c>).</summary>
    private static string OnEverybody(Need n) => n.Count == 1
        ? $"a {School(n.School!)} blade, weakness, shield, trap, damage or heal over time is on anybody in the duel"
        : $"{n.Count} {School(n.School!)} blades, weaknesses, shields, traps, damage or heals over time are on anybody in the duel, counted together";

    /// <summary>"2 power pips", "1 Fire pip", "1 shadow pip", "1 pip of their own school".</summary>
    private static string Pips(PipsEffect p)
    {
        int n = Math.Abs(p.Count);
        string pips = Plural(n, "pip", "pips");
        return p.School switch
        {
            null => $"{n} {(p.Shadow ? "shadow " : p.Power ? "power " : "")}{pips}",
            Spell.TargetSchool => $"{n} {pips} of their own school",
            PipsEffect.ChosenSchool => $"{n} {pips} of the school they chose for their school pips",
            _ => $"{n} {School(p.School)} {pips}",
        };
    }

    internal static (string One, string Many) Name(Thing what) => what switch
    {
        Thing.HelpfulCharm => ("a blade", "blades"),
        Thing.HarmfulCharm => ("a weakness", "weaknesses"),
        Thing.AnyCharm => ("a charm", "charms"),
        Thing.HelpfulWard => ("a shield", "shields"),
        Thing.HarmfulWard => ("a trap", "traps"),
        Thing.AnyWard => ("a shield or trap", "shields or traps"),
        Thing.HealOverTime => ("a heal over time", "heals over time"),
        Thing.DamageOverTime => ("damage over time", "burns over time"),
        Thing.HelpfulAura => ("a helpful aura", "helpful auras"),
        Thing.HarmfulAura => ("a harmful aura", "harmful auras"),
        Thing.AnyAura => ("an aura", "auras"),
        Thing.StunBlock => ("a stun block", "stun blocks"),
        Thing.MinionRank => ("a rank", "ranks"),
        _ => throw new ArgumentOutOfRangeException(nameof(what), what, null),
    };

    private static string Number(DamageEffect d) => d.IsRange ? $"{d.Min}{EnDash}{d.Max}" : $"{d.Min}";

    /// <summary>"a blade", "2 shields", "a heal over time", "a pip"; the harmful ones "a weakness", "2 traps", "damage over time".</summary>
    private static string Things(Hanging what, int count, bool helpful, bool number = true)
    {
        string one = (what, helpful) switch
        {
            (Hanging.Charm, true) => "blade",
            (Hanging.Charm, _) => "weakness",
            (Hanging.Ward, true) => "shield",
            (Hanging.Ward, _) => "trap",
            (Hanging.OverTime, true) => "heal over time",
            (Hanging.OverTime, _) => "damage over time",
            _ => "pip",
        };
        string many = one switch { "weakness" => "weaknesses", "heal over time" => "heals over time", "damage over time" => one, _ => one + "s" };
        return !number ? count == 1 ? one : many : count > 1 ? $"{count} {many}" : one == many ? one : $"a {one}";
    }

    /// <summary>How many effects from <paramref name="start"/> belong in one line: for a dispel, the same dispel in a row;
    /// for a charm or ward, the same kind and percent in a row where each names exactly one school (a two-school ward is
    /// authored as one effect per school) or each names no school at all (a ward for any hit); otherwise 1.</summary>
    internal static int RunLength(IReadOnlyList<SpellEffect> effects, int start)
    {
        var first = effects[start];
        int n = 1;
        if (first is AbsorbEffect)
        {
            while (start + n < effects.Count && effects[start + n] == first) n++;
            return n;
        }
        if (first is DispelEffect d)
        {
            while (start + n < effects.Count && effects[start + n] is DispelEffect next && next == d) n++;
            return n;
        }
        if (first is not (BladeEffect or WeaknessEffect or ShieldEffect or TrapEffect or CharmEffect) or BladeEffect { PerCharm: > 0 }) return 1;
        int firstCount = SchoolCount(first);   // a ward with no schools (null or empty) works for any hit
        if (firstCount > 1) return 1;
        while (start + n < effects.Count && effects[start + n].GetType() == first.GetType()
               && Pct(effects[start + n]) == Pct(first) && SchoolCount(effects[start + n]) == firstCount
               && Special(effects[start + n]) == Special(first)) n++;
        return n;
    }

    /// <summary>What tells two wards of one kind and percent apart: the number a charm changes, damage over time only, a blade that grows.</summary>
    private static (Stat?, bool) Special(SpellEffect e) => ((e as CharmEffect)?.Stat, e is TrapEffect { OverTimeOnly: true } or BladeEffect { PerCharm: > 0 });

    private static string Each(int total, int ticks, int perTick) => total == perTick * ticks ? $"{perTick} each" : $"about {perTick} each";

    internal static int SchoolCount(SpellEffect e) => SchoolsOf(e)?.Count ?? 0;

    private static string? OneSchool(SpellEffect e)
    {
        var schools = SchoolsOf(e);
        return schools is { Count: 1 } ? schools[0] : null;
    }

    internal static IReadOnlyList<string>? SchoolsOf(SpellEffect e) => e switch
    {
        BladeEffect b => b.Schools,
        WeaknessEffect w => w.Schools,
        ShieldEffect s => s.Schools,
        TrapEffect t => t.Schools,
        CharmEffect c => c.Schools,
        _ => null,
    };

    private static double Pct(SpellEffect e) => e switch
    {
        BladeEffect b => b.Percent,
        WeaknessEffect w => w.Percent,
        ShieldEffect s => s.Percent,
        TrapEffect t => t.Percent,
        CharmEffect c => c.Percent,
        _ => 0,
    };

    /// <summary>The percent as the player reads it: blade and trap plus, weakness and shield minus.</summary>
    internal static double Read(SpellEffect e) => e is WeaknessEffect or ShieldEffect ? -Pct(e) : Pct(e);

    /// <summary>The same when the target is a Balance wizard, or null when that makes no difference.</summary>
    internal static double? OnBalance(SpellEffect e) => e switch { WeaknessEffect w => -w.OnBalance, ShieldEffect s => -s.OnBalance, _ => null };

    // N-q49 (e): against a Balance wizard it counts for every hit (SchoolsFor in Core).
    private static string ForBalance(SpellEffect e) => OnBalance(e) is { } b ? $" ({Signed(b)} to any hit for a Balance wizard)" : "";

    private static IconKind IconOf(SpellEffect e) => e switch
    {
        BladeEffect => IconKind.Blade,
        WeaknessEffect => IconKind.Weakness,
        ShieldEffect => IconKind.Shield,
        CharmEffect => IconKind.Charm,
        _ => IconKind.Trap,
    };

    private static CardLine Merged(IReadOnlyList<SpellEffect> effects, int start, int run, bool onCaster, Func<string, string> say)
    {
        var first = effects[start];
        var ids = Enumerable.Range(start, run).Select(k => OneSchool(effects[k])).OfType<string>().ToArray();
        string plural = first switch
        {
            BladeEffect => "blades",
            WeaknessEffect => "weaknesses",
            ShieldEffect => "shields",
            CharmEffect { Stat: var stat } => $"{Name(stat)} charms",
            _ => "traps",
        };
        // Equal wards read as a count ("3 traps of +40% for Fire hits"), never as the same school listed again and again
        // ("one each for Fire, Fire, and Fire"). Wards with no school at all count for any hit. Only wards of different
        // schools are listed ("one each for Fire and Storm").
        bool allSame = ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1;
        string any = first is CharmEffect { Stat: not Stat.Pierce } c ? TriggerOf(c.Stat) : first is TrapEffect { OverTimeOnly: true } ? "damage over time" : "hit";
        string text = !allSame
            ? $"{Signed(Read(first))} {plural}: one each for {JoinList(Schools(ids), "and")}"
            : ids.Length == 0
                ? $"{run} {plural} of {Signed(Read(first))} for any {any}"
                : $"{run} {plural} of {Signed(Read(first))}{ForBalance(first)} for {Of(ids[..1], any.EndsWith("time", StringComparison.Ordinal) ? any : any + "s")}";
        return new(IconOf(first), say(text), null, null, Read(first), null, ids, onCaster, run);
    }

    private static CardLine Ward(SpellEffect effect, bool enemies, bool onCaster, Func<string, string> say)
    {
        var schools = SchoolsOf(effect) ?? Array.Empty<string>();
        double read = Read(effect);
        if (effect is CharmEffect charm)
        {
            string whose = enemies ? " they cast" : onCaster ? " you cast" : "";
            string line = charm.Stat switch
            {
                Stat.Healing => $"{Signed(read)} to the next {Of(schools, "heal")}{whose}",
                _ => $"{Signed(read)} {Name(charm.Stat)} for the next {Of(schools, TriggerOf(charm.Stat))}{whose}",
            };
            return new(IconKind.Charm, say(line), null, null, read, null, schools, onCaster, 1);
        }
        string hit = effect is TrapEffect { OverTimeOnly: true } ? Of(schools, "damage over time") : Of(schools, "hit");
        string tail = effect switch
        {
            BladeEffect { PerCharm: > 0 } b => $", and {Signed(b.PerCharm)} for each helpful charm already there, at most {b.MostCharms}",
            BladeEffect => "",
            WeaknessEffect => enemies ? " they make" : onCaster ? " you make" : " made",
            TrapEffect => enemies ? " they take" : onCaster ? " you take" : " taken",
            _ => " taken",   // a shield
        };
        string text = $"{Signed(read)} to the next {hit}{tail}{ForBalance(effect)}";
        return new(IconOf(effect), say(text), null, null, read, null, schools, onCaster, 1);
    }

    private static string Name(Stat stat) => stat switch
    {
        Stat.Healing => "healing",
        Stat.Accuracy => "accuracy",
        Stat.Critical => "critical chance",
        _ => "armor pierce",
    };

    private static string TriggerOf(Stat stat) => stat switch
    {
        Stat.Healing => "heal",
        Stat.Accuracy => "spell",
        _ => "hit",
    };

    /// <summary>"every second pip comes double".</summary>
    internal static string DoublePips(int every) => $"every {every switch { 2 => "second", 3 => "third", _ => $"{every}th" }} pip comes double";

    private static CardLine Aura(AuraEffect a, bool onCaster, Func<string, string> say)
    {
        var parts = ModifierText.Phrases(a.Modifiers).ToList();
        if (a.PipFromRank > 0) parts.Add($"1 {(a.PowerFromRank ? "power " : "")}pip from each spell of the other side that lands on you and costs {a.PipFromRank} pips or more");
        if (a.DoublePipEvery > 0) parts.Add(DoublePips(a.DoublePipEvery));
        string rounds = $"{a.Rounds} {Plural(a.Rounds, "round", "rounds")}{(a.Step > 0 ? $" (step {a.Step})" : "")}";
        string text = parts.Count == 0 ? $"Aura for {rounds}" : $"{string.Join(", ", parts)} for {rounds}";
        double? percent = a.IncomingPercent != 0 ? a.IncomingPercent : a.OutgoingPercent != 0 ? a.OutgoingPercent
            : a.Modifiers.Count > 0 ? a.Modifiers[0].Percent : null;
        return new(a.IsForm ? IconKind.Shadow : IconKind.Aura, say(text), null, null, percent, a.Rounds, Array.Empty<string>(), onCaster, 1);
    }
}
