using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>
/// The short text on a card, with signs in place of words, the way Wizard101's spell cards say it: "540 {fire}{damage}", "+40% {fire}{trap} ×3",
/// "2× Clear {ward} → 105 {fire}{dot} (3{round})". A sign is a name in braces: a school, or one of <see cref="Legend"/>. A space is where a line may
/// break, a no-break space is not. Pure. The same in plain words: <see cref="CardText"/>.
/// </summary>
public static class CardSigns
{
    /// <summary>Every sign besides the marks of the schools, with what it means.</summary>
    public static readonly IReadOnlyList<(string Sign, string Meaning)> Legend = new[]
    {
        ("damage", "Damage"),
        ("dot", "Damage over time"),
        ("bomb", "Damage that comes all at once, after the rounds"),
        ("drain", "Damage that heals you for half of it"),
        ("heal", "Health, healing"),
        ("hot", "Healing over time"),
        ("round", "Rounds"),
        ("pip", "Pip"),
        ("powerpip", "Power pip, or the chance of one"),
        ("enemy", "The enemy"),
        ("enemies", "Every enemy"),
        ("picked", "The enemies you pick, 1 to 4 of them"),
        ("pals", "The friends you pick, 1 to 4 of them, you too"),
        ("self", "You"),
        ("friends", "Your whole team"),
        ("ally", "A teammate, not you"),
        ("blade", "Blade: more for the next hit made"),
        ("weakness", "Weakness: less for the next hit made"),
        ("shield", "Shield: less from the next hit taken"),
        ("trap", "Trap: more from the next hit taken"),
        ("charm", "Helpful charm: blades and the like"),
        ("hex", "Harmful charm: weaknesses and the like"),
        ("ward", "Helpful ward: shields and the like"),
        ("crack", "Harmful ward: traps and the like"),
        ("absorb", "Takes this much damage for you"),
        ("stunblock", "Stops a stun"),
        ("stun", "Stunned"),
        ("aura", "Helpful aura"),
        ("badaura", "Harmful aura"),
        ("global", "Counts for everyone, until the next one like it"),
        ("out", "What its holder deals"),
        ("in", "What its holder gets"),
        ("accuracy", "Accuracy"),
        ("pierce", "Armor pierce"),
        ("critical", "Chance of a critical"),
        ("schools", "A school that depends on the wizard"),
        ("random", "A random school"),
        ("card", "A card in your hand you put this on"),
        ("minion", "Minion: fights on your side with its own spells, then leaves"),
        ("rank", "Rank of a minion, one share of its health"),
        ("shadowpip", "Shadow pip"),
        ("pact", "Shadow pact: takes one on 3 turns or costs health"),
        ("form", "Shadow form: it stands beside an aura"),
        ("block", "Chance to block a critical"),
    };

    /// <summary>The words that say what happens to something. A screen may give them a colour of their own.</summary>
    public static readonly IReadOnlySet<string> Verbs = new HashSet<string>
    {
        "Activate", "Beguile", "Clear", "Confuse", "Convert", "Detonate", "Dispel", "Extend", "Guard", "Hide", "Pacify", "Polymorph", "Protect", "Push", "Remove", "Sacrifice", "Sap", "Shorten", "Steal", "Stun", "Summon", "Swap", "Taunt", "Trade", "Turn",
    };

    private const string Gap = " ";      // no line break here

    /// <summary>One line for each thing the card does.</summary>
    public static IReadOnlyList<string> Lines(Spell spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        if (spell.Shares.Count > 0) return ForEach(spell);
        var lines = new List<string>();
        void Add(string whom, IReadOnlyList<string> more)
        {
            for (int i = 0; i < more.Count; i++) lines.Add(i == 0 && whom.Length > 0 ? $"{whom}: {more[i]}" : more[i]);
        }

        Add("{self}", spell.SelfHits.Select(h => $"{Number(h)}{Gap}{Hit(h, spell)}").ToList());
        var main = Say(spell.Effects, spell, spell.Mode);
        if (spell.SelfHits.Count > 0 && spell.Mode == TargetMode.SelfOrAlly) main[0] = "then " + main[0];
        bool first = spell.Also.Any(p => p.First);
        foreach (var part in spell.Also.Where(p => p.First)) Add(Of(part.Mode), Say(part.Effects, spell, part.Mode));
        Add(first ? Of(spell.Mode) : Whom(spell), main);
        foreach (var part in spell.Also.Where(p => !p.First)) Add(Of(part.Mode), Say(part.Effects, spell, part.Mode));
        if (spell.Better is { } better)
        {
            string then = SameHits(spell.Effects, better.Effects) is { } number ? $"{number}{Gap}each" : string.Join(" + ", Say(better.Effects, spell, spell.Mode));
            foreach (var part in better.Also) then += $", {Of(part.Mode)}: {string.Join(" + ", Say(part.Effects, spell, part.Mode))}";
            lines.Add($"or {Asks(better.Needs, better.One, spell.Mode)} → {then}");
        }
        Add("{self}", Say(spell.CasterEffects.Where(e => e is not PactEffect).ToList(), spell, TargetMode.Self));
        lines.AddRange(Say(spell.CasterEffects.Where(e => e is PactEffect).ToList(), spell, TargetMode.Self));

        // What the enchant on it did that does not show in the lines above.
        if (spell.IsX && spell.Enchant is { Damage: > 0 } more) lines.Add($"+{more.Damage}{Gap}{{damage}}");
        if (spell.Pierce > 0) lines.Add($"{Signed(spell.Pierce)}{Gap}{{pierce}}");
        if (spell.Protects != Protection.None) lines.Add(Protects(spell.Protects));
        if (spell.Cloaks) lines.Add(Hides);
        if (spell.UsedUp) lines.Add(Once);
        if (spell.Delay != Delay.None) lines.Add($"next turn, {CardText.When(spell.Delay)} your card");
        return lines;
    }

    /// <summary>"{picked}: 340/255/190/140 {death}{damage}".</summary>
    private static IReadOnlyList<string> ForEach(Spell spell)
    {
        static int Hit(IReadOnlyList<string> lines) => Math.Max(0, lines.ToList().FindIndex(l => !l.Contains('→')));      // what comes before it is done first
        var (groups, all) = Together(Enumerable.Range(1, spell.Shares.Count + 1).Select(n => Lines(spell.ForEnemies(n))).ToArray(),
            l => l.Contains('→') || l.StartsWith("{self}:", StringComparison.Ordinal) || l.StartsWith("{pact}", StringComparison.Ordinal) || l == Once, l => Hit(l) + 1);
        return groups.SelectMany(g =>
        {
            var lines = g.Lines.ToArray();
            int hit = Hit(lines);
            lines[hit] = $"{(spell.Mode == TargetMode.SelectedAllies ? "{pals}" : "{picked}")}{(groups.Count > 1 ? Gap + string.Join('/', g.For) : "")}: {lines[hit]}";
            return lines;
        }).Concat(all).Select(Breakable).ToArray();
    }

    /// <summary>Four numbers of three and four digits fill a line: what they are may stand on the next one.</summary>
    private static string Breakable(string line)
    {
        line = System.Text.RegularExpressions.Regex.Replace(line, $@"{Gap}(?={Times}\d+/)", " ");
        line = System.Text.RegularExpressions.Regex.Replace(line, $@"(\d(?:/\d){{3}}{Gap}{Times}){Gap}", "$1 ");
        int at = line.LastIndexOf('/'), end = at < 0 ? -1 : line.IndexOf(Gap, at, StringComparison.Ordinal);
        return end >= 0 && end - line.LastIndexOf(' ', at) > 15 ? line[..end] + ' ' + line[(end + 1)..] : line;
    }

    private const string Once = "once per duel";
    private const string Hides = $"Hide from{Gap}{{enemies}}";
    private static string Protects(Protection what) => $"Protect {(what == Protection.Helpful ? "{charm}{ward}" : "{hex}{crack}")}";

    private static IEnumerable<string> Enchants(EnchantEffect e)
    {
        if (e.Into is { } into) return Lines(into).Prepend($"Turn {e.FromName} to{Gap}{{{into.SchoolId}}}:");
        string does = e switch
        {
            { Damage: > 0 } => $"+{e.Damage}{Gap}{{damage}}",
            { Healing: > 0 } => $"+{e.Healing}{Gap}{{heal}}",
            { Blade: > 0 } => $"{Signed(e.Blade)}{Gap}{{blade}}",
            { Trap: > 0 } => $"{Signed(e.Trap)}{Gap}{{trap}}",
            { Shield: > 0 } => $"{Signed(-e.Shield)}{Gap}{{shield}}",
            { Protects: not Protection.None } => Protects(e.Protects),
            { Cloaks: true } => Hides,
            { Delay: not Delay.None } => $"next turn, {CardText.When(e.Delay)} your card",
            _ => string.Join(", ", new[] { (e.Accuracy, "{accuracy}"), (e.Pierce, "{pierce}") }.Where(p => p.Item1 > 0).Select(p => $"{Signed(p.Item1)}{Gap}{p.Item2}")),
        };
        var lines = new List<string> { $"{{card}}: {does}" };
        if (e.MorePips > 0) lines.Add($"+{e.MorePips}{Gap}{{pip}} to cast");
        return lines;
    }

    /// <summary>The number of several equal hits of the same schools as before, which need not be listed again.</summary>
    private static string? SameHits(IReadOnlyList<SpellEffect> before, IReadOnlyList<SpellEffect> now)
    {
        if (now.Count < 2 || now.Count != before.Count || now[0] is not DamageEffect first) return null;
        for (int i = 0; i < now.Count; i++)
            if (before[i] is not DamageEffect { Or.Count: 0 } was || now[i] is not DamageEffect { Or.Count: 0 } hit || hit.School != was.School || first with { School = hit.School } != hit) return null;
        return Number(first);
    }

    // ---- whom ----

    /// <summary>Nothing for one target of the player's choice, and nothing for what is always on oneself.</summary>
    private static string Whom(Spell spell) => spell.Mode switch
    {
        TargetMode.SingleEnemy => spell.SelfHits.Count > 0 ? "{enemy}" : "",
        TargetMode.SelfOrAlly or TargetMode.EnemyMinion or TargetMode.SelectedEnemies or TargetMode.SelectedAllies => "",
        TargetMode.OwnMinion when spell.Effects.Any(e => e is SacrificeEffect or RestartMinionEffect or SwapAllEffect) => "",
        TargetMode.Self when spell.Effects.All(e => e is SummonEffect or OneOfEffect or AuraEffect or GlobalEffect or ReshuffleEffect or EnchantEffect or ThreatEffect or ShapeEffect) => "",
        TargetMode.OtherAlly => "{ally}",
        var mode => Of(mode),
    };

    private static string Of(TargetMode mode) => mode switch
    {
        TargetMode.SingleEnemy => "{enemy}",
        TargetMode.AllEnemies => "{enemies}",
        TargetMode.Self => "{self}",
        TargetMode.OwnMinion => "{minion}",
        TargetMode.EnemyMinion => "{enemy}{minion}",
        _ => "{friends}",
    };

    private static bool OnEnemies(TargetMode mode) => mode is TargetMode.SingleEnemy or TargetMode.AllEnemies or TargetMode.EnemyMinion or TargetMode.SelectedEnemies;

    // ---- what it does ----

    private static List<string> Say(IReadOnlyList<SpellEffect> effects, Spell spell, TargetMode mode)
    {
        var lines = new List<string>();
        string perPip = spell.IsX ? " per {pip}" : "";
        for (int i = 0; i < effects.Count;)
        {
            var effect = effects[i];
            int run = 1;
            switch (effect)
            {
                case BladeEffect or WeaknessEffect or ShieldEffect or TrapEffect or CharmEffect:
                {
                    run = CardText.RunLength(effects, i);
                    var signs = Enumerable.Range(i, run).Select(k => Sign(effects[k])).ToList();
                    string percent = Signed(CardText.Read(effect)) + (CardText.OnBalance(effect) is { } b ? $" ({Signed(b)} {{balance}})" : "") + (Wizard(effect) is { } whose ? $" {whose}" : "");
                    lines.Add((signs.Distinct().Count() == 1 ? $"{percent}{Gap}{signs[0]}{(run > 1 ? $"{Gap}{Times}{run}" : "")}" : $"{percent}{Gap}{string.Join(" ", signs)}") + perPip + (effect is BladeEffect { PerCharm: > 0 } grows ? $", {Signed(grows.PerCharm)} per{Gap}{{charm}} (at most {grows.MostCharms})" : ""));
                    break;
                }

                case DamageEffect { Or.Count: > 0 } d:
                {
                    var all = d.Or.Prepend(d).ToList();
                    lines.Add(all.Select(h => Hit(h, spell)).Distinct().Count() == 1 ? $"{JoinOr(all.Select(Number).ToList())}{Gap}{Hit(d, spell)}"
                        : all.Select(Number).Distinct().Count() == 1 ? $"{Number(d)}{Gap}{JoinOr(all.Select(h => Hit(h, spell)).ToList())}"
                        : JoinOr(all.Select(h => $"{Number(h)}{Gap}{Hit(h, spell)}").ToList()));
                    break;
                }

                case DamageEffect d:
                {
                    while (i + run < effects.Count && effects[i + run] is DamageEffect { Or.Count: 0 } next && next with { School = d.School } == d) run++;
                    var hits = Enumerable.Range(i, run).Select(k => Hit((DamageEffect)effects[k], spell)).ToList();
                    string more = d.DrainPercent is 0 or 0.5 ? "" : $" ({Percent(d.DrainPercent)})";
                    if (d.PerTargetPip) more = $" per{Gap}{{enemy}}{{pip}}";
                    if (d.Backfires > 0) more += $" ({Percent(d.Backfires)}{Gap}{{self}})";
                    lines.Add($"{Number(d)}{Gap}{(hits.Distinct().Count() == 1 ? hits[0] + (run > 1 ? $"{Gap}{Times}{run}" : "") : string.Join(" + ", hits))}{perPip}{more}");
                    break;
                }

                case DotEffect dot:
                    while (i + run < effects.Count && effects[i + run] is DotEffect next && next == dot) run++;
                    lines.Add($"{Copies(run)}{dot.Total}{Gap}{School(spell.DamageSchool(dot)!)}{(dot.AtEnd ? "{bomb}" : "{dot}")}{perPip} {Rounds(dot.Ticks)}");
                    break;

                case HealEffect h: lines.Add($"{h.Amount}{Gap}{{heal}}{perPip}"); break;

                case HotEffect hot:
                    while (i + run < effects.Count && effects[i + run] is HotEffect next && next == hot) run++;
                    lines.Add($"{Copies(run)}{hot.Total}{Gap}{{hot}}{perPip} {Rounds(hot.Ticks)}");
                    break;

                // An aura card shows by its own sign that it is one.
                case AuraEffect a:
                    lines.Add($"{(a.IsForm ? "{form}" + Gap : effects.Count == 1 && spell.Mode == mode && !OnEnemies(mode) ? "" : OnEnemies(mode) ? "{badaura}" + Gap : "{aura}" + Gap)}{Gives(a)}{(a.Step > 0 ? $" step{Gap}{a.Step}" : "")}");
                    break;

                case AuraStepEffect up:
                    foreach (var next in up.Steps) lines.Add($"{{aura}} step{Gap}{next.Step - 1}{Gap}→{Gap}{next.Step}: {Gives(next)}");
                    break;

                case CasterSchoolEffect by:
                    foreach (var (schools, mine) in CardText.BySchool(by, e => string.Join("+", Say(e, spell, mode))))
                        lines.Add($"{string.Concat(schools.Select(s => $"{{{s}}}"))}{Gap}→{Gap}{string.Join(" + ", Say(mine, spell, mode))}");
                    break;

                case GlobalEffect g:
                    lines.Add((effects.Count == 1 && spell.Mode == mode && spell.CasterEffects.Count == 0 ? "" : "{global}" + Gap)
                        + string.Join(", ", new[] { Changes(g.Modifiers), g.HitCap > 0 ? $"Hits at most {g.HitCap.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}{Gap}{{damage}}" : "" }.Where(x => x.Length > 0)));
                    break;

                case PrismEffect p: lines.Add($"Convert {{{p.From}}}{{damage}} to{Gap}{{{p.To}}}{{damage}}{(p.IsCharm ? Gap + "{charm}" : "")}"); break;
                case AbsorbEffect a:
                    run = CardText.RunLength(effects, i);
                    lines.Add($"{Copies(run)}{a.Amount}{Gap}{{absorb}}{perPip}");
                    break;

                case CounterEffect:
                    while (i + run < effects.Count && effects[i + run] is CounterEffect) run++;
                    lines.Add($"Dispel {string.Join(" ", Enumerable.Range(i, run).Select(k => $"{{{((CounterEffect)effects[k]).School}}}"))}");
                    break;

                case DetonateEffect d: lines.Add($"Detonate {Many(d.Count)}{{dot}}{(d.Percent == 1.0 ? "" : $"{Gap}{Percent(d.Percent)}")}"); break;
                case ActivateEffect a: lines.Add($"Activate {Many(a.Count)}{{hot}}{(a.Percent == 1.0 ? "" : $"{Gap}{Percent(a.Percent)}")}"); break;
                case SwapEffect s: lines.Add($"Swap {Many(s.Count)}{Thing(s.What)}"); break;
                case StealEffect s: lines.Add($"Steal {Many(s.Count)}{Thing(s.What, helpful: true)}{(s.Longer > 0 ? $"{Gap}+{s.Longer}{{round}}" : "")}"); break;
                case PushEffect p: lines.Add($"Push {Many(p.Count)}{Thing(p.What, helpful: false)}{(p.School is null ? "" : $" as{Gap}{{{p.School}}}{{trap}}")}"); break;
                case CleanseEffect c: lines.Add($"Remove {Many(c.Count)}{Thing(c.What, helpful: false)}"); break;
                case ShortenEffect s: lines.Add($"Shorten {{dot}} {Minus}{s.Rounds}{{round}}"); break;
                case LengthenEffect l: lines.Add($"Extend {Many(l.Count)}{(l.Heal ? "{hot}" : "{dot}")} +{l.Rounds}{{round}}"); break;
                case PipsEffect p: lines.Add($"{(p.Count > 0 ? "+" : Minus)}{Math.Abs(p.Count)}{Gap}{Pip(p)}"); break;
                case HealWardEffect w: lines.Add($"{Signed(w.Percent)}{Gap}{{heal}}{(w.Percent > 0 ? "{ward}" : "{crack}")}"); break;
                case OpenBladesEffect o: lines.Add($"Turn {Many(o.Count)}{(o.OtherSchoolOnly ? "other" + Gap : "")}{{schools}}{{blade}} to{Gap}{{blade}}{(o.Strength == 1.0 ? "" : $" at{Gap}{Percent(o.Strength)}")}"); break;
                case LoseHealthEffect l: lines.Add($"{Minus}{Percent(l.Percent)}{Gap}{{heal}}"); break;
                case StunEffect s: lines.Add($"Stun{Gap}{Rounds(s.Rounds)}"); break;
                case StunBlockEffect b: lines.Add($"{Many(b.Count)}{{stunblock}}"); break;
                case ReshuffleEffect: lines.Add("All cards back into your deck"); break;
                case GiveCardEffect give: lines.Add($"Card: {give.Card?.Name ?? give.SpellId}"); break;
                case LosePipsEffect: lines.Add($"Lose all{Gap}{{pip}}"); break;
                case BreakShapeEffect: lines.Add("End polymorph"); break;
                case RandomShapeEffect r: lines.Add($"Polymorph, 1 of {r.Of.Count}{Gap}{Rounds(r.Rounds)}"); break;

                case DispelEffect d:
                {
                    run = CardText.RunLength(effects, i);
                    string thing = (d.Kind, d.Reach) switch
                    {
                        (DispelKind.Charm, DispelReach.All) => "{charm}{hex}",
                        (DispelKind.Charm, _) => "{charm}",
                        (_, DispelReach.All) => "{ward}{crack}",
                        _ => "{ward}",
                    };
                    lines.Add($"Remove {(d.Reach == DispelReach.Newest ? Many(run) : "all" + Gap)}{thing}");
                    break;
                }

                case SummonEffect s:
                    lines.Add($"Summon {{{s.Kinds[0].SchoolId}}}{{minion}}{(s.Kinds.Count == 1 ? "" : s.Upgrades ? $", a better one if{Gap}{{minion}}{{self}}"
                        : spell.IsX ? $" for 1{EnDash}{s.Kinds.Count}{Gap}{{pip}}" : $" ({string.Join('/', s.Kinds.Select(k => k.Rank))}{{rank}})")}");
                    break;

                case SacrificeEffect: lines.Add($"Sacrifice{Gap}{{minion}}"); break;
                case RestartMinionEffect: lines.Add("{minion} starts over"); break;
                case BorrowEffect b: lines.Add($"{{enemy}}{{minion}} helps you {Rounds(b.Turns)}"); break;
                case SwapAllEffect: lines.Add($"Trade all {{charm}}{{hex}}{{ward}}{{crack}}{{hot}}{{dot}} with{Gap}{{minion}}"); break;
                case SpikeEffect k: lines.Add($"{Signed(k.Percent)}{Gap}{string.Concat((k.Schools ?? Array.Empty<string>()).Select(School))}{{pierce}}{{crack}}"); break;

                case OneOfEffect o when o.Of.All(e => e is SummonEffect):
                {
                    var schools = o.Of.Select(e => $"{{{((SummonEffect)e).Kinds[0].SchoolId}}}").ToList();
                    lines.Add($"Summon {JoinOr(schools)}{{minion}}");
                    break;
                }

                case OneOfEffect o when o.Of.All(e => e is HotEffect h && h.Each == ((HotEffect)o.Of[0]).Each):
                    lines.Add($"{((HotEffect)o.Of[0]).Each}{Gap}{{hot}} for {JoinOr(o.Of.Select(e => $"{((HotEffect)e).Ticks}").ToList())}{Gap}{{round}}");
                    break;

                // The same blade for one school or another, perhaps twice; the same prism to one school or another: the marks of the schools once.
                case OneOfEffect o when OneBlade(o) is { } blade:
                    while (i + run < effects.Count && effects[i + run] is OneOfEffect next && OneBlade(next) == blade) run++;
                    lines.Add($"{blade}{(run == 1 ? "" : $"{Gap}{Times}{run}")}");
                    break;

                case OneOfEffect o when o.Of.All(e => e is PrismEffect { IsCharm: false } p && p.From == ((PrismEffect)o.Of[0]).From):
                    lines.Add($"Convert {{{((PrismEffect)o.Of[0]).From}}}{{damage}} to{Gap}{JoinOr(o.Of.Select(e => $"{{{((PrismEffect)e).To}}}").ToList())}{{damage}}");
                    break;

                case OneOfEffect o:
                {
                    // "+15% {blade}, +45% {blade}": the sign they share is shown once.
                    var parts = o.Of.Select(e => string.Join(" + ", Say(new[] { e }, spell, mode)).Split(Gap, 2)).ToList();
                    lines.Add(parts.All(p => p.Length == 2 && p[1] == parts[0][1]) ? $"{JoinOr(parts.Select(p => p[0]).ToList())}{Gap}{parts[0][1]}"
                        : JoinOr(parts.Select(p => string.Join(Gap, p)).ToList()));
                    break;
                }

                case PactEffect p:
                    lines.Add($"{{pact}}{Gap}{(p.OnCaster || spell.Mode == TargetMode.Self ? "{self}" : "{enemy}")}{Thing(p.What)} or {Minus}{Percent(p.Percent)}{Gap}{{heal}}");
                    break;
                case ThreatEffect t: lines.Add($"{(t.Rounds > 0 ? "Taunt" : "Pacify")}{Gap}{Rounds(Math.Abs(t.Rounds))}"); break;
                case BeguileEffect: lines.Add($"Beguile{Gap}{Rounds(1)}"); break;
                case ConfuseEffect c: lines.Add($"Confuse {Percent(c.Chance)}{Gap}{Rounds(1)}"); break;
                case GuardianEffect g: lines.Add($"Guard: back with {Percent(g.Percent)}{Gap}{{heal}}"); break;
                case AbsorbToBladeEffect a: lines.Add($"Turn {{absorb}} to {Percent(a.Share)} of it as{Gap}{{{a.School}}}{{blade}}"); break;
                case ShapeEffect s:
                    lines.Add($"Polymorph{Gap}{Rounds(s.Rounds)}");
                    lines.Add($"{{{s.Kind.SchoolId}}} {s.Kind.MaxHealth}{Gap}{{heal}}");
                    break;

                case TradeEffect t: lines.Add(Trade(t, spell, mode)); break;
                case EnchantEffect e: lines.AddRange(Enchants(e)); break;

                default: throw new NotSupportedException($"No signs for {effect.GetType().Name}.");
            }
            i += run;
        }
        return lines;
    }

    /// <summary>"+40% {out}{damage}, every 2. {pip} ×2 (4{round})".</summary>
    private static string Gives(AuraEffect a)
    {
        string pips = a.PipFromRank == 0 ? "" : $"+1{Gap}{(a.PowerFromRank ? "{powerpip}" : "{pip}")} per{Gap}{{enemy}}{Gap}{a.PipFromRank}+{{pip}}";
        string twice = a.DoublePipEvery == 0 ? "" : $"{(a.Modifiers.Count > 0 ? ", " : "")}{Times}2{Gap}{{pip}} every{Gap}{a.DoublePipEvery}{Gap}{{pip}}";
        return $"{Changes(a.Modifiers)}{pips}{twice} {Rounds(a.Rounds)}";
    }

    private static string Number(DamageEffect d) => d.IsRange ? $"{d.Min}{EnDash}{d.Max}" : $"{d.Min}";

    private static string Hit(DamageEffect d, Spell spell) =>
        $"{School(d.School == Spell.RandomSchool ? Spell.RandomSchool : spell.DamageSchool(d)!)}{(d.DrainPercent > 0 ? "{drain}" : "{damage}")}";

    /// <summary>The mark of a school, or "your {schools}" for the one of whoever casts it.</summary>
    private static string School(string id) => id == Spell.CasterSchool ? $"your{Gap}{{schools}}" : $"{{{id}}}";

    private static string Rounds(int rounds) => $"({rounds}{{round}})";
    private static string Copies(int n) => n == 1 ? "" : $"{n}{Gap}{Times}{Gap}";
    private static string Many(int n) => n == 1 ? "" : n >= CardText.All ? $"all{Gap}" : $"{n}{Gap}";

    private static string Pip(PipsEffect p) => p switch
    {
        { Shadow: true } => "{shadowpip}",
        { Power: true } => "{powerpip}",
        { School: null } => "{pip}",
        { School: Spell.TargetSchool } => "their {schools}{pip}",
        { School: PipsEffect.ChosenSchool } => "chosen {schools}{pip}",
        _ => $"{{{p.School}}}{{pip}}",
    };

    /// <summary>"+45% {fire}, {ice} or any {blade}", when the ways are the same blade for different schools; else null.</summary>
    private static string? OneBlade(OneOfEffect o) =>
        o.Of[0] is BladeEffect first && o.Of.All(e => e is BladeEffect { Schools: null or { Count: <= 1 } } b && b.Percent == first.Percent)
            ? $"{Signed(first.Percent)} {JoinOr(o.Of.Select(e => ((BladeEffect)e).Schools is [var school] ? School(school) : "any").ToList())}{Gap}{{blade}}" : null;

    private static string JoinOr(IReadOnlyList<string> parts) => $"{string.Join(", ", parts.Take(parts.Count - 1))} or {parts[^1]}";

    private static string Thing(Hanging what, bool helpful) => (what, helpful) switch
    {
        (Hanging.Charm, true) => "{charm}",
        (Hanging.Charm, _) => "{hex}",
        (Hanging.Ward, true) => "{ward}",
        (Hanging.Ward, _) => "{crack}",
        (Hanging.OverTime, true) => "{hot}",
        (Hanging.OverTime, _) => "{dot}",
        _ => "{pip}",
    };

    /// <summary>"{fire}{blade}"; "{fire}{pierce}{charm}" for a charm on something else than damage.</summary>
    private static string Sign(SpellEffect ward)
    {
        string schools = string.Concat((CardText.SchoolsOf(ward) ?? Array.Empty<string>()).Select(s => s is Spell.CasterSchool or Spell.TargetSchool ? "{schools}" : $"{{{s}}}"));
        return schools + ward switch
        {
            BladeEffect => "{blade}",
            WeaknessEffect => "{weakness}",
            ShieldEffect => "{shield}",
            TrapEffect { OverTimeOnly: true } => "{dot}{trap}",
            TrapEffect => "{trap}",
            CharmEffect c => $"{Of(c.Stat)}{(c.Percent > 0 ? "{charm}" : "{hex}")}",
            _ => throw new NotSupportedException(ward.GetType().Name),
        };
    }

    private static string? Wizard(SpellEffect ward) => CardText.SchoolsOf(ward) switch
    {
        [Spell.CasterSchool] => "your",
        [Spell.TargetSchool] => "their",
        _ => null,
    };

    private static string Of(Stat stat) => stat switch
    {
        Stat.Damage => "{damage}",
        Stat.Healing => "{heal}",
        Stat.Accuracy => "{accuracy}",
        Stat.Pierce => "{pierce}",
        Stat.Critical => "{critical}",
        Stat.Drain => "{drain}",
        Stat.StunResist => "{stunblock}",
        Stat.Block => "{block}",
        _ => "{powerpip}",
    };

    /// <summary>"+25% {out}{storm}{damage}, +5% {accuracy}".</summary>
    private static string Changes(IReadOnlyList<Modifier> modifiers) => string.Join(", ", ModifierText.Grouped(modifiers).Select(g =>
        g.First.Stat == Stat.Turn ? $"Convert {(g.First.Incoming ? "{in}" : "{out}")}{{{g.First.School}}}{{damage}} to{Gap}{{{g.First.To}}}{{damage}}"
        : g.First.Stat == Stat.Intercept ? $"Guard {{friends}}{Gap}{Percent(g.First.Percent)}"
        : Signed(g.First.Percent) + (g.Schools is [Spell.CasterSchool] ? " your" : g.Schools is [Spell.TargetSchool] ? " their" : "") + Gap
        + (g.First.Stat is Stat.Damage or Stat.Healing || g.First.Incoming ? g.First.Incoming ? "{in}" : "{out}" : "")
        + string.Concat(g.Schools.Select(s => s is Spell.CasterSchool or Spell.TargetSchool ? "{schools}" : $"{{{s}}}")) + Of(g.First.Stat)));

    // ---- what it asks for ----

    private static string Trade(TradeEffect t, Spell spell, TargetMode mode)
    {
        if (t.Needs.Count == 0 && !t.ToCaster) return string.Join(" + ", Say(t.Then, spell, mode));
        if (t.Needs.Count == 0) return $"{{self}}: {string.Join(" + ", Say(t.Then, spell, TargetMode.Self))}";
        var first = t.Needs[0];
        bool bring = t.Then.All(e => e is SummonEffect);      // who gets a minion goes without saying
        string pay = (t.ToCaster && !bring && mode != TargetMode.Self ? "{self}: " : "") + (spell.AddsToHit(t) ? "+" : "") + string.Join(" + ", Say(t.Then, spell, t.ToCaster ? TargetMode.Self : mode));
        if (t is { SplitsAt: > 0, Then: [AuraEffect aura] }) pay = pay.Replace(Rounds(aura.Rounds), $"({aura.Rounds}{{round}}{Gap}each)", StringComparison.Ordinal);      // they add up
        if (t.Then.Count == 0) return $"Remove {Many(t.Times)}{Thing(first.What)}{Holder(first, mode, always: false)}";
        if (first.What == Core.Thing.MinionRank && mode == TargetMode.EnemyMinion) return $"Sap {Many(first.Count)}{{rank}} of{Gap}{{enemy}}{{minion}} → {pay}";
        if (t.Times == 1 || t.Needs.Count > 1 || first.What == Core.Thing.Health) return $"{Asks(t.Needs, false, mode)} → {pay}";
        return first.Taking == Taking.Nothing
            ? $"{pay} per{Gap}{Many(first.Count)}{Thing(first.What)}{Holder(first, mode, always: true)} (max{Gap}{t.Times})"
            : $"{t.Times}{Times}{Gap}{(first.What == Core.Thing.MinionRank ? "Sap" : "Clear")} {Asked(first, mode)} → {pay}";
    }

    /// <summary>"Clear 2{Gap}{charm} &amp; {ward}", "if {heal} ≤ 33% {self}/{enemy}".</summary>
    private static string Asks(IReadOnlyList<Need> needs, bool one, TargetMode mode)
    {
        if (one && needs is [var a, var b] && a with { OnCaster = b.OnCaster } == b && a.Taking == Taking.Nothing)
            return $"if {Asked(a, mode, who: false)}{Gap}{Holder(a, mode, always: true)}/{Holder(b, mode, always: true)}";
        string and = one ? " or " : " & ";
        var taken = needs.Where(n => n.Taking != Taking.Nothing).Select(n => Asked(n, mode)).ToList();
        var there = needs.Where(n => n.Taking == Taking.Nothing).Select(n => Asked(n, mode)).ToList();
        return taken.Count == 0 ? $"if {string.Join(and, there)}"
            : $"{(needs[0].What == Core.Thing.MinionRank ? "Sap" : "Clear")} {string.Join(and, taken)}{(there.Count == 0 ? "" : $"{and}if {string.Join(and, there)}")}";
    }

    private static string Asked(Need n, TargetMode mode, bool who = true)
    {
        string thing = Thing(n.What), whom = who ? Holder(n, mode, always: n.Taking == Taking.Nothing || n.What == Core.Thing.MinionRank) : "";
        return n switch
        {
            // What hangs on everybody of a school (Mr. Last-Page's pages): its charms, wards and effects over time, whoever has them.
            { What: Core.Thing.Hanging } => $"{(n.Count == 1 ? "" : $"{n.Count}+{Gap}")}{{{n.School}}}{{charm}}{{hex}}{{ward}}{{crack}}{{dot}}{{hot}}",
            { What: Core.Thing.MinionRank, Taking: Taking.Nothing, AtMost: false, Count: 1 } => "{minion}" + whom,
            { What: Core.Thing.Health } => $"{{heal}}{Gap}{(n.AtMost ? "≤" : "≥")}{Gap}{n.Count}%{(whom.Length > 0 ? Gap + whom : "")}",
            { AtMost: true, Count: 0 } => $"no{Gap}{thing}{whom}",
            { AtMost: true } => $"≤{Gap}{n.Count}{Gap}{thing}{whom}",
            { Count: 1, Taking: not Taking.All } => thing + whom,
            _ => $"{n.Count}{(n.Taking == Taking.Them ? "" : "+")}{Gap}{thing}{whom}",
        };
    }

    /// <summary>Whose it is. On its target a card that takes something need not say it.</summary>
    private static string Holder(Need n, TargetMode mode, bool always) =>
        n.OnEither ? "{self}{enemy}" : mode == TargetMode.Self ? n.What == Core.Thing.MinionRank ? "{self}" : "" : n.OnCaster ? "{self}" : always && OnEnemies(mode) ? "{enemy}" : "";

    private static string Thing(Thing what) => what switch
    {
        Core.Thing.HelpfulCharm => "{charm}",
        Core.Thing.HarmfulCharm => "{hex}",
        Core.Thing.AnyCharm => "{charm}{hex}",
        Core.Thing.HelpfulWard => "{ward}",
        Core.Thing.HarmfulWard => "{crack}",
        Core.Thing.AnyWard => "{ward}{crack}",
        Core.Thing.HealOverTime => "{hot}",
        Core.Thing.DamageOverTime => "{dot}",
        Core.Thing.HelpfulAura => "{aura}",
        Core.Thing.HarmfulAura => "{badaura}",
        Core.Thing.AnyAura => "{aura}{badaura}",
        Core.Thing.StunBlock => "{stunblock}",
        Core.Thing.Stun => "{stun}",
        Core.Thing.MinionRank => "{minion}{rank}",
        _ => "{heal}",
    };
}
