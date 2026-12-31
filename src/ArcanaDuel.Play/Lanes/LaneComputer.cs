using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>Plays for one player of a match. It sees what a person sees: the board, its own hand and its own pips. It rolls only its own dice, so the same match gives the same plays.</summary>
public sealed class LaneComputer
{
    private readonly int _player, _side, _every;
    private readonly bool _easy;
    private readonly SeededRandom _dice;
    private int _next;

    public LaneComputer(int player, Difficulty difficulty, int seed)
    {
        (_player, _side, _easy, _dice) = (player, LaneMatch.SideOf(player), difficulty == Difficulty.Easy, new SeededRandom(unchecked(seed * 17 + player)));
        _every = difficulty switch { Difficulty.Easy => 35, Difficulty.Hard => 8, _ => 18 };
        _next = _every;
    }

    /// <summary>To be asked after every step of the match: plays a card now and then.</summary>
    public void Think(LaneMatch match)
    {
        if (match.Now < _next || match.Result is not null) return;
        _next = match.Now + _every;
        if (Choose(match) is { } play) match.Play(_player, play.Hand, play.Lane);
    }

    /// <summary>The card and the lane it would play now, or null: it waits.</summary>
    public (int Hand, int Lane)? Choose(LaneMatch match)
    {
        var me = match.Side(_player);
        var can = Enumerable.Range(0, LaneRules.Hand).Where(h => me.Hand[h].Cost * LaneRules.Pip <= me.Pips).ToArray();
        if (_easy && _dice.NextDouble() < 0.12 && Throw(match, me) is { } any) return any;
        if (can.Length == 0) return null;
        int Cost(int h) => me.Hand[h].Cost;
        if (_easy && _dice.NextDouble() < 0.5) return Allowed(match, can[Roll(can.Length)], Roll(LaneRules.Lanes));

        // What is out there, in pips worth of health.
        var strength = new double[2, LaneRules.Lanes];
        var near = new int[LaneRules.Lanes];
        foreach (var m in match.Monsters)
        {
            // Those at a wizard are out of the lane.
            if (m.Fight?.Wizard is not null) continue;
            strength[m.Side, m.Lane] += m.Card.Cost * (0.3 + 0.7 * m.Health / m.MaxHealth);
            if (m.Side != _side) near[m.Lane] = Math.Max(near[m.Lane], m.Way);
        }
        double Danger(int lane) => strength[1 - _side, lane] - strength[_side, lane];

        // Somebody comes and nobody stops them: the card that is just enough, else the best there is once they are near.
        int threat = Enumerable.Range(0, LaneRules.Lanes).Where(l => strength[1 - _side, l] > 0 && Danger(l) > 0.5).OrderByDescending(l => near[l]).FirstOrDefault(-1);
        if (threat >= 0)
        {
            double need = Danger(threat);
            var enough = can.Where(h => Cost(h) >= need).OrderBy(Cost).ToArray();
            if (enough.Length > 0) return Allowed(match, enough[0], threat);
            if (near[threat] > LaneRules.Length * 4 / 10) return Allowed(match, can.MaxBy(Cost), threat);
            return null;
        }

        // Monsters first, they stay on the board. A side spell only with pips to spare, or once it does much more than it costs.
        if (!_easy && Throw(match, me, me.Pips >= 7 * LaneRules.Pip ? 0.75 : 1.0) is { } spell) return spell;

        // Quiet: save up, then help the lane that is won already or open the emptiest one.
        int save = match.IsFast ? 5 : 8;
        if (me.Pips < save * LaneRules.Pip) return null;
        var ahead = Enumerable.Range(0, LaneRules.Lanes).Where(l => strength[_side, l] > 0).OrderBy(Danger).ToArray();
        int lane = ahead.Length > 0 && _dice.NextDouble() < 0.6 ? ahead[0] : Roll(LaneRules.Lanes);
        return Allowed(match, can.MaxBy(Cost), lane);
    }

    /// <summary>The side spell that does the most for its pips now, and the duel it goes to. Null = none is worth it.</summary>
    private (int Hand, int Fight)? Throw(LaneMatch match, LaneSide me, double most = 0.4)
    {
        (int Hand, int Fight)? best = null;
        for (int i = 0; i < me.Spells.Length; i++)
        {
            var spell = me.Spells[i];
            if (spell.Cost * LaneRules.Pip > me.Pips) continue;
            int hand = LaneRules.Hand + i;
            var guards = match.Defenders(_side).Where(d => d.Health > 0).ToArray();
            if (guards.Any(d => d.Minion is not null)) guards = guards.Where(d => d.Minion is not null).ToArray();
            if (match.WhyNot(_player, hand, 0) is null) Take(hand, 0, spell, guards.Select(g => ((double)g.Health, (double)Math.Max(g.Most, g.Health))).ToArray(), []);
            foreach (var f in match.Fights)
            {
                // The round going on may be the last one: then it would come too late. One spell of mine at a time is enough.
                if (match.WhyNot(_player, hand, f.Id) is not null || f.Round == 0 || f.Waiting.Any(w => w.Side == _side)) continue;
                var here = f.Places.Where(p => p.Inside).Select(p => (p.Side, p.Id, Health: match.HealthOf(p.Id))).Where(p => p.Health > 0).ToArray();
                (double, double)[] Of(int side)
                {
                    var up = here.Where(p => p.Side == side).ToArray();
                    if (up.Any(p => p.Id < 0 && !LaneMatch.IsWizard(p.Id))) up = up.Where(p => !LaneMatch.IsWizard(p.Id)).ToArray();
                    return up.Select(p => ((double)p.Health, (double)(p.Id > 0 ? match.Monster(p.Id)!.MaxHealth : match.Defender(p.Id).MaxHealth))).ToArray();
                }
                var (mine, theirs) = (Of(_side), Of(1 - _side));
                if (mine.Length > 0 && theirs.Length > 0) Take(hand, f.Id, spell, mine, theirs, here.Any(p => p.Side != _side && match.Heals(p.Id)));
            }
        }
        return best;

        void Take(int hand, int fight, LaneSpell spell, (double Health, double Most)[] mine, (double Health, double Most)[] theirs, bool healed = false)
        {
            double worth = Worth(spell, mine, theirs, healed) / spell.Cost;
            if (worth > most) (most, best) = (worth, (hand, fight));
        }
    }

    /// <summary>What a side spell does here, in pips: about 400 health for one.</summary>
    private static double Worth(LaneSpell spell, (double Health, double Most)[] mine, (double Health, double Most)[] theirs, bool healed)
    {
        const double pip = 400;
        double sum = theirs.Sum(t => t.Health), own = mine.Sum(m => m.Health);
        // Nobody is helped who loses anyway or has won already.
        bool close = theirs.Length == 0 || (own < 3 * sum && sum < 3 * own);
        double strongest = Math.Min(theirs.Select(t => t.Health).DefaultIfEmpty().Max(), mine.Max(m => m.Health));
        return spell.Effect switch
        {
            HealEffect h => (spell.Everyone ? mine.Sum(m => Math.Min(h.Amount, m.Most - m.Health)) : Math.Min(h.Amount, mine.MinBy(m => m.Health / m.Most) is var low ? low.Most - low.Health : 0)) / pip * (close ? 1 : .4),
            AbsorbEffect a => close ? Math.Min(a.Amount, sum) / pip * .9 : 0,
            DamageEffect d => theirs.Length == 0 ? 0 : (spell.Everyone ? theirs.Sum(t => Math.Min(d.Max, t.Health)) : Math.Min(d.Max, theirs.Min(t => t.Health))) / pip,
            // Only against somebody who heals, once there is something to heal.
            AuraEffect => close && healed ? Math.Min(800, theirs.Sum(t => t.Most - t.Health)) / 2 / pip : 0,
            // One for everybody does it once for each of them.
            _ => !close ? 0 : spell.Everyone ? (spell.Harms ? theirs : mine).Sum(m => Math.Min(m.Health, strongest)) / 1200 : strongest / 1200,
        };
    }

    private int Roll(int of) => Math.Min((int)(_dice.NextDouble() * of), of - 1);

    /// <summary>This card in this lane, or in another when this one is full.</summary>
    private (int, int)? Allowed(LaneMatch match, int hand, int lane)
    {
        for (int i = 0; i < LaneRules.Lanes; i++)
            if (match.WhyNot(_player, hand, (lane + i) % LaneRules.Lanes) is null) return (hand, (lane + i) % LaneRules.Lanes);
        return null;
    }
}
