using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>
/// The log lines for one step. Pure and deterministic: they come only from the step and its before and after views, and
/// they never name anything an enemy holds. Parts carry a role (name of our side, name of the other side, damage, heal,
/// school, emphasis), never colour or formatting. Team 0 is the player's side.
/// <para>Wiring: <c>step with { Log = LogText.For(step) }</c>.</para>
/// </summary>
public static class LogText
{
    /// <summary>The lines for the duel log on the screen (user, 2026-12-05): only the spells and what they did in damage and healing, damage
    /// and healing over time, who is defeated or back, and the end. No pips, draws, discards or effects. A pass IS said (user 2026-12-09, P1 note 11:
    /// "the combat log should say if someone passes", every mode): a wizard that chose to pass, had nothing to cast, or lost the turn to a stun.</summary>
    public static IReadOnlyList<LogLine> Short(DuelStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        switch (step)
        {
            case DuelStep.Cast c:
            {
                var lines = new List<LogLine>();
                AddCast(c, () => new Line(step), l => lines.Add(l.Done()), brief: true);
                return lines;
            }
            case DuelStep.OverTimeTicked or DuelStep.OutOfCards or DuelStep.Defeated or DuelStep.Revived or DuelStep.DuelOver or DuelStep.PersonLeft or DuelStep.PersonBack:
                return For(step);
            case DuelStep.Passed:
                return For(step);
            case DuelStep.PactTurned { Damage: > 0 }:
                return For(step);
            case DuelStep.BossSays or DuelStep.SpellChanged:
                return For(step);
            default:
                return Array.Empty<LogLine>();
        }
    }

    public static IReadOnlyList<LogLine> For(DuelStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var lines = new List<LogLine>();
        void Add(Line l) => lines.Add(l.Done());
        Line New() => new(step);

        switch (step)
        {
            case DuelStep.DuelStarted:
                Add(New().Text("The duel begins. ")
                    .Add(step.After.StartingTeam == 0 ? "Your side" : "The other side", LogRole.Emphasis)
                    .Text(" goes first."));
                break;

            case DuelStep.RoundStarted r:
                var round = New().Add($"Round {r.Round}", LogRole.Emphasis);
                if (step.After.FastPvP) round.Text($". Fast PvP: damage +{Math.Round(DuelState.FastBoostAt(r.Round) * 100)}%, pierce +{Math.Round(DuelState.FastPierce * 100)}%.");
                Add(round);
                break;

            case DuelStep.PipGained p:
                Add(New().Who(p.Seat).Text(p.IsPower ? " gains a power pip." : " gains a pip."));
                break;

            case DuelStep.PipTurned { School: { } school } p:
                Add(New().Who(p.Seat).Text(" turns a power pip into a ").Add(School(school), LogRole.School).Text(" pip."));
                break;

            case DuelStep.PipTurned p:
                Add(New().Who(p.Seat).Text(" turns a pip into a power pip."));
                break;

            case DuelStep.PipSchoolChosen p:
                Add(New().Text("Your next school pips will be ").Add(School(p.School), LogRole.School).Text("."));
                break;

            case DuelStep.CardsDrawn d:
                Add(New().Who(d.Seat).Text($" draws {d.Count} {Plural(d.Count, "card", "cards")}."));
                break;

            case DuelStep.CardDiscarded d:
            {
                // The card was in the hand before this step; only the player's own card id is known.
                string? name = d.CardId is { } id ? step.Before.Hand.FirstOrDefault(c => c.Id == id)?.Spell.FullName : null;
                var l = New().Who(d.Seat).Text(" discards ");
                Add(name is null ? l.Text("a card.") : l.Add(name, LogRole.Emphasis).Text("."));
                break;
            }

            case DuelStep.CardEnchanted e:
            {
                string? Name(int? id) => step.Before.Hand.FirstOrDefault(c => c.Id == id)?.Spell.FullName;
                var l = New().Who(e.Seat);
                Add(Name(e.EnchantId) is { } enchant && Name(e.OnId) is { } on
                    ? l.Text(" puts ").Add(enchant, LogRole.Emphasis).Text(" on ").Add(on, LogRole.Emphasis).Text(".")
                    : l.Text(" puts an enchant on a card."));
                break;
            }

            case DuelStep.CardsFused f:
            {
                string? Name(DuelView view, int? id) => view.Hand.FirstOrDefault(c => c.Id == id)?.Spell.FullName;
                var l = New().Who(f.Seat);
                Add(Name(step.Before, f.AId) is { } a && Name(step.Before, f.BId) is { } b && Name(step.After, f.MadeId) is { } made
                    ? l.Text(" fuses ").Add(a, LogRole.Emphasis).Text(" and ").Add(b, LogRole.Emphasis).Text(" into ").Add(made, LogRole.Emphasis).Text(".")
                    : l.Text(" fuses two cards."));
                break;
            }

            case DuelStep.TreasureDrawn t:
            {
                string? name = t.CardId is { } id ? step.After.Hand.FirstOrDefault(c => c.Id == id)?.Spell.FullName : null;
                var l = New().Who(t.Seat).Text(" draws a treasure card");
                Add(name is null ? l.Text(".") : l.Text(": ").Add(name, LogRole.Emphasis).Text("."));
                break;
            }

            case DuelStep.Reshuffled s:
                Add(New().Who(s.Seat).Text(" puts the used cards back in the deck."));
                break;

            case DuelStep.OverTimeTicked o:
                if (o.IsHeal)
                    Add(New().Who(o.Seat).Text(" heals ").Add($"{o.Amount}", LogRole.Heal).Text(" over time."));
                else
                    Add(New().Who(o.Seat).Text(" takes ").Add($"{o.Amount}", LogRole.Damage).Text(" ")
                        .Add(School(o.SchoolId), LogRole.School).Text(" damage over time."));
                break;

            case DuelStep.Cast c:
                AddCast(c, New, Add);
                break;

            case DuelStep.Passed p:
                Add(Pass(New(), p));
                break;

            case DuelStep.StunBlocked s:
                Add(New().Who(s.Seat).Text("'s stun block stops a stun."));
                break;

            case DuelStep.OutOfCards o:
                Add(New().Who(o.Seat).Text(" has run out of cards.", LogRole.Emphasis));
                break;

            case DuelStep.Defeated d:
                Add(New().Who(d.Seat).Text(" is defeated.", LogRole.Emphasis));
                break;

            case DuelStep.Revived r:
                Add(New().Who(r.Seat).Text(" is back in the duel.", LogRole.Emphasis));
                break;

            case DuelStep.AuraEnded a:
                Add(New().Who(a.Seat).Text(a.IsForm ? "'s shadow form ends." : "'s aura ends."));
                break;

            case DuelStep.ShadowPipGained p:
                Add(New().Who(p.Seat).Text(" gains a ").Add("shadow pip", LogRole.Emphasis).Text("."));
                break;

            case DuelStep.PipReturned p:
                Add(New().Who(p.Seat).Text(" gets a pip back."));
                break;

            case DuelStep.PactTurned p:
            {
                var (one, many) = CardText.Name(p.What);
                Add(p.Turn switch
                {
                    PactTurn.Fed => New().Text("The shadow creature of ").Who(p.Maker).Text($" takes {one} from ").Who(p.Holder).Text("."),
                    PactTurn.Grew => New().Text("The shadow creature of ").Who(p.Maker).Text(" finds no ").Add(many, LogRole.Emphasis).Text(" on ").Who(p.Holder).Text(" and grows."),
                    PactTurn.Replaced => p.Damage == 0 ? New().Who(p.Maker).Text("'s old shadow pact is over.")
                        : New().Who(p.Maker).Text("'s old shadow pact ends early and costs ").Add($"{p.Damage}", LogRole.Damage).Text(" health."),
                    _ => p.Damage == 0 ? New().Who(p.Maker).Text("'s shadow pact is over and costs nothing.")
                        : New().Who(p.Maker).Text("'s shadow pact is over and costs ").Add($"{p.Damage}", LogRole.Damage).Text(" health."),
                });
                break;
            }

            case DuelStep.ShapeEnded s:
                Add(New().Who(s.Seat).Text($" is no longer {Article(s.Was.Name)}."));
                break;

            case DuelStep.Arrived m:
                Add(New().Who(m.Seat).Text(" joins the duel."));
                break;

            case DuelStep.MinionCame m:
                Add(New().Who(m.Owner).Text(" brings ").Who(m.Seat).Text(" into the duel."));
                break;

            case DuelStep.MinionLeft m:
                Add(New().Who(m.Seat, step.Before).Text(m.Reason switch
                {
                    MinionExit.Defeated => " is defeated.",
                    MinionExit.Replaced => " makes room for another one.",
                    MinionExit.Sacrificed => " is given up.",
                    _ => " is done and leaves.",
                }));
                break;

            case DuelStep.PersonLeft p:
                Add(New().Who(p.Seat).Text(" left. The computer plays on.", LogRole.Emphasis));
                break;

            case DuelStep.PersonBack p:
                Add(New().Who(p.Seat).Text(" is back and plays on.", LogRole.Emphasis));
                break;

            case DuelStep.BossSays b:
                Add(New().Who(b.Seat).Text(" says: ").Add(b.Words, LogRole.Emphasis));
                break;

            case DuelStep.SpellChanged ch:
                Add(Changed(New(), ch));
                break;

            case DuelStep.Planned:          // shown on the plate, not in the log
                break;

            case DuelStep.ChoosePrompt:
                Add(New().Add("Your turn.", LogRole.Emphasis));
                break;

            case DuelStep.DuelOver o:
            {
                string rounds = $"{o.Rounds} {Plural(o.Rounds, "round", "rounds")}";
                string text = o.Fled ? "You fled the duel."
                    : o.Ending == DuelEnding.OtherSideLeft ? "The other side left the duel. Your side wins."
                    : o.Ending == DuelEnding.ConnectionLost ? "The connection was lost. This duel does not count."
                    : o.Ending == DuelEnding.OutOfStep ? "The computers did not agree about the duel. It does not count."
                    : o.Winner == 0 ? $"Your side wins after {rounds}."
                    : o.Winner == 1 ? $"The other side wins after {rounds}."
                    : $"The duel is a draw after {rounds}.";
                Add(New().Add(text, LogRole.Emphasis));
                break;
            }

            default:
                throw new NotSupportedException($"No log text for {step.GetType().Name}.");
        }
        return lines;
    }

    // ---- a cast: one line for the cast, then one per thing that happened ----

    /// <param name="brief">Only the cast, the damage, the healing and the drain: for <see cref="Short"/>.</param>
    /// <summary>"Deacon cheats: Ana's Tidewall becomes 30% for every school (was 60% ice)."</summary>
    private static Line Changed(Line line, DuelStep.SpellChanged ch)
    {
        line.Who(ch.Boss).Text(" cheats: ").Who(ch.Caster).Text("'s ").Spell(ch.Was, ch.Was.FullName);
        static (double Percent, IReadOnlyList<string>? Schools)? Ward(Spell s) => s.AllEffects.Select(e => e switch
        {
            BladeEffect b => ((double, IReadOnlyList<string>?)?)(b.Percent, b.Schools),
            ShieldEffect w => (w.Percent, w.Schools),
            TrapEffect t => (t.Percent, t.Schools),
            _ => null,
        }).FirstOrDefault(x => x is not null);
        static string Of((double Percent, IReadOnlyList<string>? Schools) w) =>
            Percent(w.Percent) + " " + (w.Schools is { Count: > 0 } s ? JoinList(s.Select(School).ToArray()) : "for every school");
        string to = ch.ToBoss ? " lands on it instead" : "";
        if (Ward(ch.Was) is { } was && Ward(ch.Now) is { } now && Of(was) != Of(now))
            return line.Text($"{to}{(to.Length > 0 ? " and" : "")} becomes {Of(now)} (was {Of(was)}).");
        return line.Text(to.Length > 0 ? to + "." : " changes.");
    }

    private static void AddCast(DuelStep.Cast c, Func<Line> make, Action<Line> add, bool brief = false)
    {
        string spell = c.Spell.FullName;
        string treasure = c.IsTreasure ? " (treasure)" : "";

        if (c.Outcome == CastOutcome.Fizzled)
        {
            add(make().Who(c.Caster).Text(" casts ").Spell(c.Spell, spell + treasure).Text(" and it fizzles."));
            return;
        }
        if (c.Outcome == CastOutcome.Countered)
        {
            bool paidMana = Mana(c.After, c.Caster) < Mana(c.Before, c.Caster);
            add(make().Who(c.Caster).Text(" casts ").Spell(c.Spell, spell + treasure).Text($", and a dispel stops it. The pips {(paidMana ? "and the mana are" : "are")} lost."));
            return;
        }
        if (c.Outcome == CastOutcome.Rejected)
        {
            add(make().Who(c.Caster).Text(" cannot pay for ").Spell(c.Spell, spell).Text("."));
            return;
        }

        if (c.Outcome == CastOutcome.Delayed)
        {
            add(make().Who(c.Caster).Text(" casts ").Spell(c.Spell, spell + treasure).Text(". It comes next turn."));
            return;
        }

        add(c.Arrives
            ? make().Who(c.Caster).Text("'s ").Spell(c.Spell, spell + treasure).Text(" arrives.")
            : c.IsCheat
            ? make().Who(c.Caster).Text(" cheats and casts ").Spell(c.Spell, spell).Text(".")
            : make().Who(c.Caster).Text(" casts ").Spell(c.Spell, spell + treasure).Text("."));

        // A spell that hits with several schools: the numbers are added up, so no school is named. Nor when a prism turned a hit, nor for over-time damage that a card calls in at once.
        var (gained, lost) = Changes(c.Before, c.After, c.Caster);
        var schools = c.Spell.AllEffects.Any(e => e is ActivateEffect) ? Array.Empty<string>() : c.Spell.AllEffects.Select(c.Spell.DamageSchool).OfType<string>().Distinct().ToArray();
        if (lost.Concat(c.Hits.SelectMany(h => h.Lost)).Any(e => e.Kind == CombatantEffectKind.Prism)) schools = Array.Empty<string>();

        int drained = 0;
        foreach (var hit in c.Hits)
        {
            if (hit.Damage > 0 || hit.Crit || hit.Blocked || (c.Spell.IsDamaging && hit.Healing == 0 && hit.Drained == 0 && hit.Target.Team != c.Caster.Team))
            {
                var l = make().Who(hit.Target);
                if (hit.Damage > 0)
                {
                    l.Text(" takes ");
                    // Each hit by itself: every one of them met its own shield and trap.
                    var parts = hit.Strikes.Count > 1 ? hit.Strikes : new[] { hit.Damage };
                    for (int i = 0; i < parts.Count; i++)
                    {
                        if (i > 0) l.Text(i == parts.Count - 1 ? " and " : ", ");
                        l.Add($"{parts[i]}", LogRole.Damage);
                    }
                    l.Text(" ");
                    if (schools.Length == 1) l.Add(School(schools[0]), LogRole.School).Text(" ");
                    l.Text("damage");
                    if (hit.Crit) l.Text(", a critical hit");
                    if (hit.Blocked) l.Text(", critical blocked");
                    l.Text(".");
                }
                else
                {
                    l.Text(" takes no damage");
                    if (hit.Blocked) l.Text(", critical blocked");
                    l.Text(".");
                }
                add(l);
            }
            if (hit.Healing > 0)
                add(make().Who(hit.Target).Text(" heals ").Add($"{hit.Healing}", LogRole.Heal).Text("."));
            if (hit.Drained > 0)
            {
                drained += hit.Drained;
                add(make().Who(c.Caster).Text(" drains ").Add($"{hit.Drained}", LogRole.Heal).Text(" health."));
            }
            if (brief) continue;
            int pips = hit.Target == c.Caster ? Count(c.After, c.Caster) - Paid(c) : Count(c.After, hit.Target) - Count(c.Before, hit.Target);
            if (pips != 0) add(make().Who(hit.Target).Text($" {(pips > 0 ? "gets" : "loses")} {Math.Abs(pips)} {Plural(Math.Abs(pips), "pip", "pips")}."));
            int shadow = Shadow(c.After, hit.Target) - Shadow(c.Before, hit.Target) + (hit.Target == c.Caster && !c.Arrives ? c.Spell.ShadowPips : 0);
            if (shadow != 0) add(make().Who(hit.Target).Text($" {(shadow > 0 ? "gets" : "loses")} {Math.Abs(shadow)} shadow {Plural(Math.Abs(shadow), "pip", "pips")}."));
            if (c.Spell.AllEffects.Any(e => e is RandomShapeEffect) && c.After.Wizards.FirstOrDefault(w => w.Seat == hit.Target)?.Shape is { } turned)
                add(make().Who(hit.Target).Text($" is {Article(turned.Kind.Name)} for {turned.RoundsLeft} rounds: {turned.Kind.MaxHealth} health and other cards."));
            AddMinion(c, hit.Target, make, add);
            // The caster's own changes are worked out above from the two views (blades used up, wards put up by the card).
            if (hit.Target != c.Caster) AddChanges(hit.Target, hit.Gained, hit.Lost, make, add);
        }

        int extra = c.CasterHealing - drained;
        if (extra > 0)
            add(make().Who(c.Caster).Text(" heals ").Add($"{extra}", LogRole.Heal).Text("."));
        if (brief) return;

        if (c.After.Wizards.FirstOrDefault(w => w.Seat == c.Caster)?.Shape is { } shape && c.Spell.Effects is [ShapeEffect])
            add(make().Who(c.Caster).Text($" is {Article(shape.Kind.Name)} for {shape.RoundsLeft} rounds: {shape.Kind.MaxHealth} health and other cards."));
        AddChanges(c.Caster, gained, lost, make, add);

        if (c.After.Global is { } global && c.Spell.Id == global.Id)
        {
            var l = make().Text("For everyone now: ")
                .Add(string.Join(", ", c.Spell.Effects.Concat(c.Spell.CasterEffects).OfType<GlobalEffect>()
                    .SelectMany(g => ModifierText.Phrases(g.Modifiers).Concat(g.HitCap > 0 ? new[] { $"no hit does more than {g.HitCap.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} damage" } : Array.Empty<string>()))), LogRole.Emphasis).Text(".");
            if (c.Before.Global is { } old && old.Id != global.Id) l.Text($" {old.Name} is over.");
            add(l);
        }
    }

    /// <summary>What a card did to a minion besides hits, heals and the like.</summary>
    private static void AddMinion(DuelStep.Cast c, Seat seat, Func<Line> make, Action<Line> add)
    {
        if (c.Before.Wizards.FirstOrDefault(w => w.Seat == seat)?.Minion is not { } was || c.After.Wizards.FirstOrDefault(w => w.Seat == seat) is not { Minion: { } now } minion) return;
        if (now.BorrowedTurns > was.BorrowedTurns)
            add(make().Who(seat).Text(" helps ").Who(c.Caster).Text($" for {now.BorrowedTurns} {Plural(now.BorrowedTurns, "turn", "turns")}."));
        if (now.RanksLeft < was.RanksLeft)
            add(make().Who(seat).Text($" loses {(was.RanksLeft - now.RanksLeft == 1 ? "a rank" : $"{was.RanksLeft - now.RanksLeft} ranks")}: {now.RanksLeft} left, health at most {minion.MaxHealth}."));
        if (now.CastsLeft > was.CastsLeft) add(make().Who(seat).Text(" starts over."));
    }

    /// <summary>The mana somebody has; null for whoever needs none.</summary>
    private static int? Mana(DuelView view, Seat seat) => view.Wizards.FirstOrDefault(w => w.Seat == seat)?.Mana;

    private static int Shadow(DuelView view, Seat seat) => view.Wizards.FirstOrDefault(w => w.Seat == seat)?.ShadowPips ?? 0;

    private static string Article(string name) => $"{("AEIOU".Contains(name[0], StringComparison.Ordinal) ? "an" : "a")} {name}";

    private static int Count(DuelView view, Seat seat) => view.Wizards.FirstOrDefault(w => w.Seat == seat) is { } w ? w.AllPips : 0;

    /// <summary>How many pips the caster had left when it had paid, with the one that came back: that has a line of its own.</summary>
    private static int Paid(DuelStep.Cast c)
    {
        if (c.Before.Wizards.FirstOrDefault(w => w.Seat == c.Caster)?.Pips is not { } pool) return 0;
        if (!c.Arrives) pool.TrySpend(c.Spell);
        return pool.Count + (c.PipCameBack ? 1 : 0);
    }

    private static void AddChanges(Seat seat, IReadOnlyList<CombatantEffect> gained, IReadOnlyList<CombatantEffect> lost,
        Func<Line> make, Action<Line> add)
    {
        foreach (var e in gained)
            add(make().Who(seat).Text(" gains ").Add(EffectText.Label(e), LogRole.Emphasis).Text("."));
        foreach (var e in lost)
            add(make().Who(seat).Text(" loses ").Add(EffectText.Label(e), LogRole.Emphasis).Text("."));
    }

    /// <summary>What one wizard gained and lost between two views: effects only in the after, and only in the before.</summary>
    private static (IReadOnlyList<CombatantEffect> Gained, IReadOnlyList<CombatantEffect> Lost) Changes(
        DuelView before, DuelView after, Seat seat)
    {
        var was = before.Wizards.FirstOrDefault(w => w.Seat == seat)?.Effects ?? Array.Empty<CombatantEffect>();
        var now = after.Wizards.FirstOrDefault(w => w.Seat == seat)?.Effects ?? Array.Empty<CombatantEffect>();
        return (Subtract(now, was), Subtract(was, now));
    }

    /// <summary>The effects in <paramref name="all"/> not matched one-for-one by <paramref name="remove"/>, in order.
    /// Effects compare by content (the school list inside a record would compare by reference).</summary>
    private static IReadOnlyList<CombatantEffect> Subtract(IReadOnlyList<CombatantEffect> all, IReadOnlyList<CombatantEffect> remove)
    {
        var rest = remove.ToList();
        var result = new List<CombatantEffect>();
        foreach (var e in all)
        {
            int i = rest.FindIndex(r => Same(r, e));
            if (i >= 0) rest.RemoveAt(i);
            else result.Add(e);
        }
        return result;
    }

    private static bool Same(CombatantEffect a, CombatantEffect b) =>
        a.Kind == b.Kind && a.Percent == b.Percent && a.Amount == b.Amount
        && a.Remaining == b.Remaining && a.SpellId == b.SpellId && a.FromTreasure == b.FromTreasure
        && a.Schools.SequenceEqual(b.Schools) && a.Stat == b.Stat && a.OverTimeOnly == b.OverTimeOnly && a.To == b.To && a.IsCharm == b.IsCharm && a.AtEnd == b.AtEnd
        && a.Protected == b.Protected && a.Cloaked == b.Cloaked && a.What == b.What && a.ByOther == b.ByOther && a.Power == b.Power
        && a.Modifiers.SequenceEqual(b.Modifiers);

    // ---- passes ----

    private static Line Pass(Line l, DuelStep.Passed p)
    {
        l.Who(p.Seat);
        return p.Reason switch
        {
            PassReason.ChoseTo when p.After.Wizards.Any(w => w.Seat == p.Seat && w.Minion is not null) => l.Text(" waits."),
            PassReason.ChoseTo => l.Text(" passes."),
            PassReason.NoPlace => l.Text(" passes: no free place for a minion."),
            PassReason.NoMinion => l.Text(" passes: there is no minion for that card."),
            PassReason.OnlyForFusing => l.Text(" passes: in PvP that card is only for fusing."),
            PassReason.NoCards => l.Text(" passes: no cards in hand."),
            PassReason.Stunned => l.Text(" is stunned and loses the turn."),
            PassReason.TargetUnavailable => l.Text(" passes: the target is gone."),
            PassReason.NotInHand => l.Text(" passes: the card is not in hand."),
            PassReason.NothingPlanned => l.Text(" passes: it was down when the round was planned."),
            _ => l.Text(" passes."),
        };
    }

    // ---- line builder ----

    private sealed class Line
    {
        private readonly DuelStep _step;
        private readonly List<LogPart> _parts = new();

        public Line(DuelStep step) => _step = step;

        public Line Text(string text, LogRole role = LogRole.Plain) => Add(text, role);

        public Line Add(string text, LogRole role)
        {
            _parts.Add(new LogPart(text, role));
            return this;
        }

        /// <summary>A wizard's name, coloured by side. Looked up in the after view, then the before view.</summary>
        public Line Who(Seat seat, DuelView? inView = null)
        {
            var w = inView?.Wizards.FirstOrDefault(x => x.Seat == seat) ?? _step.After.Wizards.FirstOrDefault(x => x.Seat == seat) ?? _step.Before.Wizards.FirstOrDefault(x => x.Seat == seat);
            return Add(w?.Name ?? "A wizard", seat.Team == 0 ? LogRole.PlayerName : LogRole.EnemyName);
        }

        /// <summary>The name of a spell, with the spell, so the screen can show its card.</summary>
        public Line Spell(Spell spell, string text)
        {
            _parts.Add(new LogPart(text, LogRole.Spell) { Card = spell });
            return this;
        }

        public LogLine Done() => new(_parts.ToArray());
    }
}
