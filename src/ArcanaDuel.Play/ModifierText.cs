using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>Words for what auras and globals change. Pure.</summary>
public static class ModifierText
{
    /// <summary>"+25% Fire damage dealt", "−50% healing done", "+20% armor pierce". Equal changes to several schools are one phrase.</summary>
    public static IReadOnlyList<string> Phrases(IReadOnlyList<Modifier> modifiers) =>
        Grouped(modifiers).Select(g => g.First switch
        {
            { Stat: Stat.Turn } m => $"{School(m.School!)} hits {(m.Incoming ? "taken" : "dealt")} count as {School(m.To!)}",
            { Stat: Stat.Intercept } m => $"takes {Percent(m.Percent)} of what hits a teammate",
            _ => Signed(g.First.Percent) + Lead(g.Schools) + " " + g.First.Stat switch
            {
                Stat.Damage => g.First.Incoming ? "damage taken" : "damage dealt",
                Stat.Healing => g.First.Incoming ? "healing received" : "healing done",
                Stat.Accuracy => "accuracy",
                Stat.Pierce => g.First.Incoming ? "armor pierce for hits taken" : "armor pierce",
                Stat.Critical => "critical chance",
                Stat.Drain => g.First.Incoming ? "damage taken from hits that drain" : "damage of hits that drain",
                Stat.StunResist => "chance to resist a stun",
                Stat.Block => "chance to block a critical",
                _ => "power pip chance",
            } + Tail(g.Schools),
        }).ToArray();

    /// <summary>The same for the small signs beside a wizard: "+25% Fire dealt", "+20% pierce".</summary>
    public static IReadOnlyList<string> Labels(IReadOnlyList<Modifier> modifiers) =>
        Grouped(modifiers).Select(g => g.First switch
        {
            { Stat: Stat.Turn } m => $"{School(m.School!)} to {School(m.To!)}",
            { Stat: Stat.Intercept } m => $"guards {Percent(m.Percent)}",
            _ => Signed(g.First.Percent) + Lead(g.Schools) + " " + g.First.Stat switch
            {
                Stat.Damage => g.First.Incoming ? "taken" : "dealt",
                Stat.Healing => g.First.Incoming ? "healing received" : "healing",
                Stat.Accuracy => "accuracy",
                Stat.Pierce => g.First.Incoming ? "pierce taken" : "pierce",
                Stat.Critical => "critical",
                Stat.Drain => g.First.Incoming ? "drains taken" : "drains",
                Stat.StunResist => "stun resist",
                Stat.Block => "block",
                _ => "power pips",
            } + Tail(g.Schools),
        }).ToArray();

    /// <summary>"its Fire hits do 25% more damage". <paramref name="whose"/> is "its" for an aura, "everyone's" for a global.</summary>
    public static IReadOnlyList<string> Sentences(IReadOnlyList<Modifier> modifiers, string whose)
    {
        string on = whose == "its" ? "it" : "everyone";
        return Grouped(modifiers).Select(g =>
        {
            var m = g.First;
            string school = Lead(g.Schools), tail = Tail(g.Schools), much = Percent(m.Percent), more = m.Percent > 0 ? "more" : "less";
            return m.Stat switch
            {
                Stat.Damage when m.Incoming => $"{Start(school, "hits")}{tail} on {on} do {much} {more} damage",
                Stat.Damage => $"{whose}{school} hits{tail} do {much} {more} damage",
                Stat.Healing when m.Incoming => $"heals on {on} give {much} {more} health",
                Stat.Healing => $"{whose}{school} heals{tail} give {much} {more} health",
                Stat.Accuracy => $"{whose}{school} spells{tail} are {much} {more} likely to work",
                Stat.Pierce when m.Incoming => $"{Start(school, "hits")}{tail} on {on} go through {much} {more} of shields and resist",
                Stat.Pierce => $"{whose}{school} hits{tail} go through {much} {more} of shields and resist",
                Stat.Critical => $"{whose}{school} hits{tail} have {much} {more} chance of a critical",
                Stat.Turn => $"{School(m.School!)} hits {(m.Incoming ? $"on {on}" : $"of {(whose == "its" ? "this wizard" : "everyone")}")} count as {School(m.To!)}",
                Stat.Intercept => $"{on} takes {much} of the damage that hits a teammate",
                Stat.Drain when m.Incoming => $"{Start(school, "hits")}{tail} that drain {on} do {much} {more} damage",
                Stat.Drain => $"{whose}{school} hits that drain do {much} {more} damage",
                Stat.StunResist => $"{on} resists {much} of all stuns",
                Stat.Block => $"{on} blocks {much} {more} criticals",
                _ => $"{whose} chance of power pips is {much} {(m.Percent > 0 ? "higher" : "lower")}",
            };
        }).ToArray();
    }

    /// <summary>What a set of changes adds up to for one kind of number.</summary>
    internal static double Sum(IReadOnlyList<Modifier>? modifiers, Stat stat, string school, bool incoming = false) =>
        modifiers?.Where(m => m.Stat == stat && m.Incoming == incoming && (m.School is null || m.School == school)).Sum(m => m.Percent) ?? 0.0;

    private static string Start(string school, string word) => school.Length == 0 ? word : $"{school[1..]} {word}";

    private static string Lead(IReadOnlyList<string> schools) =>
        schools.Count == 0 || schools[0] is Spell.CasterSchool or Spell.TargetSchool ? "" : " " + JoinList(Schools(schools));

    private static string Tail(IReadOnlyList<string> schools) =>
        schools.Count == 0 ? "" : schools[0] switch { Spell.CasterSchool => " of your school", Spell.TargetSchool => " of their school", _ => "" };

    internal static IEnumerable<(Modifier First, IReadOnlyList<string> Schools)> Grouped(IReadOnlyList<Modifier> modifiers) =>
        modifiers.GroupBy(m => (m.Stat, m.Incoming, m.Percent, Any: m.School is null or Spell.CasterSchool or Spell.TargetSchool ? m.School ?? "" : "one"))
            .Select(g => (g.First(), (IReadOnlyList<string>)g.Where(m => m.School is not null).Select(m => m.School!).ToArray()));
}
