using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Builds the one-against-one duels the duelist is measured on and writes one out as text, with both hands, so a
/// person can judge the moves. The dump runs only when ARCANA_DUEL_LOG names the file to write:
/// <c>ARCANA_DUELS="myth:greedy:PvE:3;fire:ice:PvP:0"</c> (Team A's school, Team B's school or "greedy" for the greedy
/// opponent with the same wizard, the format, the seed). "myth:greedy:PvE:lost5" picks the first five lost seeds.
/// </summary>
public class DuelistDuelLog
{
    internal const int RoundCap = 50;
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    internal static CharacterDef CharFor(string school) =>
        Pack.Characters.First(c => c.Build.Deck?.Id == $"deck.wizard-{school}");

    /// <summary>A duelist holds Team A. Team B is a duelist too, or the greedy opponent with the same wizard.
    /// The starting side alternates with the seed.</summary>
    internal static (DuelState State, DuelOutcome Outcome) Play(string a, string b, DuelFormat format, int seed,
        Func<DuelState, Action<DuelEvent>>? listen = null, Func<IDuelController, IDuelController>? wrap = null)
    {
        bool greedy = b == "greedy";
        var (ca, cb) = (CharFor(a), CharFor(greedy ? a : b));
        var slotB = greedy
            ? new EncounterSlot(cb.Id, ControllerKind.Player)
            : new EncounterSlot(cb.Id, ControllerKind.Ai) { Wizard = true };
        var encounter = new EncounterDef($"m.{a}.{b}", $"{a} vs {b}",
            new[] { new EncounterSlot(ca.Id, ControllerKind.Ai) { Wizard = true } }, new[] { slotB }) { Format = format };
        var players = new Dictionary<string, IDuelController> { [cb.Id] = new GreedyAiController(Array.Empty<Spell>()) };
        var (state, built) = EncounterBuilder.Build(Pack, encounter, players);
        var controllers = wrap is null ? built
            : built.ToDictionary(p => p.Key, p => p.Key == state.TeamA[0] ? wrap(p.Value) : p.Value);
        var outcome = new DuelEngine(new SeededRandom(seed)).Run(state, controllers, RoundCap, format, seed % 2, listen?.Invoke(state));
        return (state, outcome);
    }

    [Fact]
    public void Write_duels_as_text()
    {
        if (Environment.GetEnvironmentVariable("ARCANA_DUEL_LOG") is not { Length: > 0 } path) return;
        var sb = new StringBuilder();
        foreach (var spec in Environment.GetEnvironmentVariable("ARCANA_DUELS")!.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = spec.Split(':');
            var format = p[2] == "PvE" ? DuelFormat.PvE : DuelFormat.PvPAlternating;
            var seeds = p[3].StartsWith("lost", StringComparison.Ordinal)
                ? Enumerable.Range(0, 1000).Where(s => { var r = Play(p[0], p[1], format, s); return r.Outcome.Winner == r.State.TeamB; })
                    .Take(int.Parse(p[3][4..]))
                : new[] { int.Parse(p[3]) };
            foreach (int seed in seeds) sb.Append(Text(p[0], p[1], format, seed)).AppendLine();
        }
        File.WriteAllText(path, sb.ToString());
    }

    private static string Text(string a, string b, DuelFormat format, int seed)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== {a} (duelist, A) against {(b == "greedy" ? $"{a} (greedy, B)" : $"{b} (duelist, B)")}, {format}, seed {seed} ===");
        Play(a, b, format, seed, state =>
        {
            string Who(Combatant c) => c == state.TeamA[0] ? "A" : "B";
            string Cards(IEnumerable<Card> cards) => string.Join(", ", cards.Select(c =>
                $"{c.Spell.Id[(c.Spell.Id.IndexOf('.') + 1)..]}({c.Spell.PipCost}){(c.IsTreasure ? "*" : "")}"));
            void Status(Combatant c)
            {
                var fx = string.Join(" ", c.Effects.Select(e => e.Kind switch
                {
                    CombatantEffectKind.DamageOverTime or CombatantEffectKind.HealOverTime => $"{e.Kind}:{e.Amount}x{e.Remaining}",
                    _ => $"{e.Kind}{(e.Percent == 0 ? "" : $"{e.Percent * 100:+0;-0}%")}{(e.Schools.Count == 0 ? "" : $"/{string.Join("+", e.Schools)}")}",
                }));
                sb.AppendLine($"  {Who(c)} {c.Health}/{c.MaxHealth} hp, {c.Pips.PlainPips} pips + {c.Pips.PowerPips} power, " +
                              $"deck {c.Cards!.MainCount} side {c.Cards.SideCount} [{fx}] hand: {Cards(c.Cards.Hand)}");
            }
            return e =>
            {
                switch (e)
                {
                    case DuelEvent.DuelStarted s: sb.AppendLine($"Team {(s.StartingTeam == 0 ? "A" : "B")} starts."); break;
                    case DuelEvent.RoundStarted r: sb.AppendLine($"Round {r.Round}"); Status(state.TeamA[0]); Status(state.TeamB[0]); break;
                    case DuelEvent.PipGained p: sb.AppendLine($"    {Who(p.Combatant)} gains a {(p.IsPower ? "power " : "")}pip"); break;
                    case DuelEvent.CardsDrawn d: sb.AppendLine($"    {Who(d.Combatant)} draws {Cards(d.Cards)}"); break;
                    case DuelEvent.CardDiscarded d: sb.AppendLine($"    {Who(d.Combatant)} discards {Cards(new[] { d.Card })}"); break;
                    case DuelEvent.TreasureDrawn d: sb.AppendLine($"    {Who(d.Combatant)} draws treasure {Cards(new[] { d.Card })}"); break;
                    case DuelEvent.OverTimeTicked t: sb.AppendLine($"    {Who(t.Combatant)} {(t.IsHeal ? "heals" : "takes")} {t.Amount} over time"); break;
                    case DuelEvent.Passed p: sb.AppendLine($"  > {Who(p.Combatant)} passes ({p.Reason})"); break;
                    case DuelEvent.Defeated d: sb.AppendLine($"    {Who(d.Combatant)} is defeated"); break;
                    case DuelEvent.SpellCast c:
                        var res = c.Result;
                        string on = res.Targets.Count == 0 ? "" : $" on {string.Join("+", res.Targets.Select(t => Who(t.Target)))}";
                        sb.AppendLine($"  > {Who(res.Caster)} casts {Cards(new[] { c.Card! })}{on}: " + (res.Landed
                            ? $"{(res.TotalDamage > 0 ? $"{res.TotalDamage} damage" : "lands")}{(res.TotalHealing + res.CasterHealing > 0 ? $", heals {res.TotalHealing + res.CasterHealing}" : "")}"
                            : $"{res.Outcome}"));
                        break;
                    case DuelEvent.DuelOver o:
                        sb.AppendLine($"Over after {o.Outcome.Rounds} rounds: {(o.Outcome.Winner is null ? "draw" : o.Outcome.Winner == state.TeamA ? "A wins" : "B wins")}"
                                      + $" (A {state.TeamA[0].Health}, B {state.TeamB[0].Health})");
                        break;
                }
            };
        });
        return sb.ToString();
    }
}
