using System.Globalization;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The 339 versions in the pack against what was read off the user's pictures (<c>docs/spellements/read</c> and <c>shares.txt</c>, how to
/// read them: the README there). The notes and each card are put into the same words here, for one to four picked enemies, without the
/// script that made the cards. A number that goes wrong in the pack, the loader or the mapping shows up.
/// </summary>
public class VersionCardTests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Pack = SampleContent.StarterPackNoLanes;
    private static readonly Spell[] Versions = Pack.Spells.Where(s => s.VersionOf is not null).ToArray();

    private static readonly string[] Schools = ["balance", "death", "fire", "ice", "life", "myth", "storm"];

    private sealed record Note(string Key, string Ours, string Letter, string Cost, string Level, string[] Texts);

    /// <summary>The notes, with the text for one, two, three and four enemies where they differ.</summary>
    private static Note[] Notes()
    {
        var entries = JsonDocument.Parse(string.Concat(Cards226Tests.ReadTable("list.json"))).RootElement.EnumerateArray()
            .Select(e => (School: e.GetProperty("school").GetString()!, Spell: e.GetProperty("spell").GetString()!, Path: e.GetProperty("path").GetString()!, Ours: e.GetProperty("ours").GetString()!)).ToArray();
        var shares = Cards226Tests.ReadTable("shares.txt").Select(l => l.Split('|', 3)).ToDictionary(p => p[0], p => p[2]);
        var all = new List<Note>();
        foreach (string school in Schools)
        {
            var lines = Cards226Tests.ReadTable($"read.{school}.txt").Select(l => l.Trim().Split('|', 4)).ToDictionary(p => p[0]);
            var spells = entries.Where(e => e.School == school).GroupBy(e => e.Spell).OrderBy(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
            for (int i = 0; i < spells.Length; i++)
                foreach (var e in spells[i])
                {
                    var p = lines[i + e.Path];
                    string key = $"{school} {i}{e.Path}";
                    string[] texts = shares.TryGetValue(key, out string? row) ? Enumerable.Range(0, 4).Select(n => For(row, n)).ToArray() : [p[3]];
                    all.Add(new(key, e.Ours, e.Path, p[1], p[2], texts));
                }
            Assert.Equal(lines.Count, spells.Sum(g => g.Count()));
        }
        return all.ToArray();
    }

    /// <summary>"damage {565/445/340/260}" for so many enemies.</summary>
    private static string For(string row, int n)
    {
        for (int at; (at = row.IndexOf('{')) >= 0;)
        {
            int end = row.IndexOf('}', at);
            row = row[..at] + row[(at + 1)..end].Split('/')[n] + row[(end + 1)..];
        }
        return row;
    }

    // ---- what the card does, in the words of the notes ------------------------------------------------------------------------------

    private static string P(double p) => Math.Round(Math.Abs(p) * 100).ToString(CultureInfo.InvariantCulture) + "%";
    private static string S(double p) => (p < 0 ? "-" : "+") + P(p);
    private static string Of(IReadOnlyList<string>? schools) => schools is null ? "" : " " + string.Join("+", schools);
    private static string Of(string? school) => school is null ? "" : " " + school;

    private static string Show(SpellEffect e) => e switch
    {
        DamageEffect { Or.Count: > 0 } d => string.Join(" or ", d.Or.Prepend(d with { Or = [] }).Select(Show)),
        DamageEffect d => (d.DrainPercent == 0.5 ? "drain " : d.DrainPercent == 0 ? "damage " : "?") + d.Min + (d.IsRange ? "-" + d.Max : "") + Of(d.School),
        DotEffect { AtEnd: true } d => $"bomb {d.Total} after {d.Ticks}{Of(d.School)}",
        DotEffect d => $"dot {d.Total} over {d.Ticks}{Of(d.School)}",
        HotEffect h => $"hot {h.Total} over {h.Ticks}",
        HealEffect h => $"heal {h.Amount}",
        AbsorbEffect a => $"absorb {a.Amount}",
        BladeEffect b => "blade " + P(b.Percent) + Of(b.Schools),
        WeaknessEffect w => "weakness " + P(w.Percent) + Of(w.Schools),
        ShieldEffect s => "shield " + P(s.Percent) + Of(s.Schools),
        TrapEffect { OverTimeOnly: false } t => "trap " + P(t.Percent) + Of(t.Schools),
        SpikeEffect s => "spike " + P(s.Percent) + Of(s.Schools),
        CharmEffect { Stat: Stat.Healing, Schools: null } c => "healCharm " + S(c.Percent),
        CharmEffect { Stat: Stat.Pierce, Percent: > 0 } c => "pierceCharm " + P(c.Percent) + Of(c.Schools),
        HealWardEffect h => "healWard " + S(h.Percent),
        PipsEffect { Shadow: false } p => $"pips +{p.Count}{(p.Power ? " power" : "")}{Of(p.School)}",
        AuraEffect { IsForm: false, PipFromRank: 0, Modifiers: [{ To: null } m] } a => $"aura{(m.Incoming ? " incoming" : "")} {m.Stat.ToString().ToLowerInvariant()} {S(m.Percent)}{Of(m.School)} for {a.Rounds}",
        DetonateEffect d => $"detonate {d.Count} dot {P(d.Percent)}",
        ActivateEffect a => $"activate {a.Count} hot {P(a.Percent)}",
        LengthenEffect l => $"lengthen {l.Count} {(l.Heal ? "hot" : "dot")} by {l.Rounds}",
        StealEffect s => $"steal {s.Count} {s.What}{(s.Longer > 0 ? " and lengthen by " + s.Longer : "")}".ToLowerInvariant(),
        PushEffect { School: null } p => $"push {p.Count} {p.What}".ToLowerInvariant(),
        SwapEffect s => $"swap {s.Count} {s.What}",
        SummonEffect s => "minion" + (s.Upgrades ? " upgrade" : ""),
        OneOfEffect o => "one of " + string.Join(" / ", o.Of.Select(Show)),
        PactEffect => "pact",
        _ => throw new InvalidOperationException(e.ToString()),
    };

    private static IEnumerable<string> Steps(SpellEffect e, string side)
    {
        if (e is not TradeEffect t) return [Show(e) + (e is PactEffect ? "" : side)];
        string needs = string.Join(" and ", t.Needs.Select(n => $"{n.What}{(n.OnCaster ? "@caster" : n.OnEither ? "@either" : "@enemy")}{(n.Taking == Taking.Nothing ? " stays" : n.Taking == Taking.Them && n.Count == 1 ? "" : "?")}"));
        string to = t.ToCaster ? " @caster" : side;
        return [$"{t.Times} {needs} for {string.Join(", ", t.Then.Select(x => Show(x) + to))}{(t.SplitsAt > 0 ? " joined " + t.SplitsAt : "")}"];
    }

    /// <summary>Everything one cast does, the steps before the first hit apart from those after it.</summary>
    private static string Card(Spell s)
    {
        string better = s.Better is { } b ? $" | instead if {string.Join(" and ", b.Needs.Select(n => $"{n.Count} {n.What}{(n.OnCaster ? "@caster" : "@enemy")}"))}: {string.Join(" ; ", b.Effects.Select(Show))}" : "";
        var steps = s.Effects.SelectMany(e => Steps(e, "")).ToList();
        int hit = steps.FindIndex(IsHit);
        var after = steps.Skip(Math.Max(hit, 0)).Concat(s.SelfHits.Select(h => Show(h) + " @caster")).Concat(s.CasterEffects.SelectMany(e => Steps(e, " @caster")))
            .Concat(s.Also.SelectMany(p => p.Mode == TargetMode.AllAllies ? p.Effects.SelectMany(e => Steps(e, " @allAllies")) : ["?"]));
        return string.Join(" ; ", steps.Take(hit)) + " > " + string.Join(" ; ", after.Order(StringComparer.Ordinal)) + better;
    }

    private static bool IsHit(string step) => step.StartsWith("damage") || step.StartsWith("drain") || step.StartsWith("dot") || step.StartsWith("bomb");

    // ---- what the notes say, in the same words ----------------------------------------------------------------------------------------

    private static readonly Dictionary<string, Thing> Things = new()
    {
        ["hot"] = Thing.HealOverTime, ["dot"] = Thing.DamageOverTime, ["minion"] = Thing.MinionRank, ["helpfulCharm"] = Thing.HelpfulCharm, ["harmfulCharm"] = Thing.HarmfulCharm,
        ["helpfulWard"] = Thing.HelpfulWard, ["harmfulWard"] = Thing.HarmfulWard, ["helpfulAura"] = Thing.HelpfulAura, ["harmfulAura"] = Thing.HarmfulAura,
    };

    private static bool Good(string thing) => thing is "hot" or "helpfulCharm" or "helpfulWard" or "helpfulAura";

    /// <summary>One thing the notes say, as many times as it lands, with who gets it.</summary>
    private static IEnumerable<string> Told(string text, string school, bool allies)
    {
        var w = text.Split(' ').ToList();
        string? said = w[^1][0] == '@' ? w[^1] : null;
        if (said is not null) w.RemoveAt(w.Count - 1);
        int times = 1;
        if (w[0].Length == 2 && w[0][1] == 'x') { times = w[0][0] - '0'; w.RemoveAt(0); }
        if (w.IndexOf("in") is > 0 and var at)       // "640 over 4 in 2": two of 320
        {
            times = int.Parse(w[at + 1]);
            w.RemoveRange(at, 2);
            w[1] = (int.Parse(w[1]) / times).ToString();
        }
        bool self = w[0] is "blade" or "shield" or "hot" or "pips" or "activate" or "minion" or "pierceCharm" or "heal" or "absorb" || (w[0] == "healCharm" && w[1][0] == '+') || (w[0] == "lengthen" && w[2] == "hot");
        for (int i = 2; i < w.Count; i++)
            w[i] = w[i] switch { "casterSchool" => "caster", "targetSchool" => w[0] == "damage" ? "random" : "target", var x => x };
        if (w[0] is "damage" or "dot" or "bomb" && w[^1] == school) w.RemoveAt(w.Count - 1);       // the school of the card goes without saying
        if (w[0] == "steal" || w[0] == "push") w[2] = w[2] is "hot" or "dot" ? "overtime" : w[2].Replace("harmful", "").ToLowerInvariant();
        if (w[0] == "swap") w[2] = Things[w[2]].ToString();
        if (w[0] == "minion") w = w[^1] == "upgrade" ? ["minion", "upgrade"] : ["minion"];
        if (w[0] == "random") w = (w[1] == "helpfulCharm" ? "one of blade 25% / healCharm +35%" : "one of weakness 25% / healCharm -65%").Split(' ').ToList();
        string side = said switch { "@caster" => " @caster", null when self && !allies => " @caster", _ => "" };
        return Enumerable.Repeat(string.Join(" ", w) + side, times);
    }

    private static IEnumerable<string> Trade(string text, string school, int joined)
    {
        int at = text.IndexOf(" for ", StringComparison.Ordinal);
        var (asks, gives) = (text[..at].Split(' '), text[(at + 5)..]);
        if (gives.IndexOf(" joined ", StringComparison.Ordinal) is > 0 and var j) (joined, gives) = (int.Parse(gives[(j + 8)..]), gives[..j]);
        int times = asks[0] == "if" ? 1 : int.Parse(asks[1]);
        string Needs(bool stays)
        {
            if (asks[0] == "if") return "HarmfulAura@enemy stays and HarmfulAura@caster stays";
            string what = asks[2];
            bool gambit = asks[0] == "gambit", mine = asks.Length > 3 ? asks[3] == "@caster" : what != "minion" && Good(what) == gambit;
            return $"{Things[what]}{(asks.Length > 3 && asks[3] == "@any" ? "@either" : mine ? "@caster" : "@enemy")}{(stays || asks[0] is "echo" or "per" ? " stays" : "")}";
        }
        var all = gives.Split(" & ").SelectMany(g => Told(g, school, false)).ToArray();
        bool friends = asks is [.., "@allAllies"];
        if (friends) all = all.Select(g => g.Replace(" @caster", " @allAllies")).ToArray();
        var sides = all.GroupBy(g => g.EndsWith(" @caster")).ToArray();
        bool overTime = all.Any(g => g.StartsWith("dot") || g.StartsWith("hot") || g.StartsWith("bomb"));
        string together = times == 1 ? "" : all.Any(g => g.StartsWith("aura")) || (gives.StartsWith("minion") && times > 1) ? " joined 99" : joined > 0 && overTime ? " joined " + joined : "";
        return sides.Select((g, i) => $"{times} {Needs(stays: i < sides.Length - 1)} for {string.Join(", ", g)}{together}");
    }

    /// <summary>Cards on one enemy where what several gambits bring lands as one, and as two from this number on (mechanics.md, section 21).</summary>
    private static readonly Dictionary<string, int> Joined = new()
    {
        ["life 7B"] = 3, ["life 23B"] = 4, ["myth 36B"] = 5, ["fire 35B"] = 99, ["fire 7B"] = 4, ["fire 14B"] = 3, ["fire 34B"] = 4, ["fire 34C"] = 3, ["life 25B"] = 3,
    };

    private static string Text(string text, string key)
    {
        string school = key.Split(' ')[0], better = "";
        text = text.Replace("dot ? casterSchool", "dot 90 over 3 casterSchool").Replace("hot ? minion", "minion fire");       // not printed
        bool allies = text.Contains("Allies ;") || text.Contains("@ally");
        if (text.IndexOf(" ; instead if gambit ", StringComparison.Ordinal) is > 0 and var i)
        {
            var parts = text[(i + 21)..].Split(" ; ");
            better = $" | instead if {string.Join(" and ", parts[0].Split(" and ").Select(n => n.Split(' ')).Select(n => $"{n[0]} {Things[n[1]]}{(Good(n[1]) ? "@caster" : "@enemy")}"))}: {string.Join(" ; ", parts.Skip(1).SelectMany(p => Told(p, school, false)))}";
            text = text[..i];
        }
        var steps = new List<string>();
        foreach (string s in text.Replace(" ; or ; ", " or ").Split(" ; "))
            if (s.StartsWith("removeShield")) steps.Add($"{s.Split(' ')[1]} HelpfulWard@enemy for ");
            else if (s.Split(' ')[0] is "gambit" or "clear" or "echo" or "per" or "sap" or "if") steps.AddRange(Trade(s, school, Joined.GetValueOrDefault(key)));
            else if (s == "pact") steps.Add(s);
            else if (s.Contains(" or ")) steps.Add(string.Join(" or ", s.Split(" or ").SelectMany(h => Told(h, school, false))));
            else steps.AddRange(Told(s, school, allies && s.Contains("ll")));
        int hit = steps.FindIndex(IsHit);
        return string.Join(" ; ", steps.Take(hit)) + " > " + string.Join(" ; ", steps.Skip(Math.Max(hit, 0)).Order(StringComparer.Ordinal)) + better;
    }

    /// <summary>N-q49 (user 2026-12-20, "Fix all five"): where the game's own record (phase3-cards-check.md) says more than the picture. What the card does instead.</summary>
    private static readonly Dictionary<string, string> Ruled = new()
    {
        ["ice 28B for 1"] = "1 HelpfulAura@enemy for shield 80% target @caster > damage 310",
        ["life 16B for 1"] = " > 7 HarmfulWard@enemy for blade 20% ; hot 950 over 5 ; hot 950 over 5",
        ["life 16B for 2"] = " > 7 HarmfulWard@enemy for blade 20% ; hot 670 over 4 ; hot 670 over 4",
        ["life 16B for 3"] = " > 7 HarmfulWard@enemy for blade 20% ; hot 490 over 4 ; hot 490 over 4",
        ["life 16B for 4"] = " > 7 HarmfulWard@enemy for blade 20% ; hot 585 over 3",
        ["myth 37B for 1"] = " > 1 DamageOverTime@enemy stays and HelpfulWard@caster for detonate 1 dot 100% ; damage 145 ; detonate 1 dot 100%",
    };

    [Fact]
    public void Every_version_does_what_its_picture_says()
    {
        var notes = Notes();
        Assert.Equal(339, notes.Length);
        Assert.Equal(339, Versions.Length);
        var wrong = new List<string>();
        foreach (var n in notes)
        {
            var (card, spell) = (Pack.Spell(n.Ours), Pack.Spell($"{n.Ours}.{n.Letter.ToLowerInvariant()}"));
            for (int i = 0; i < n.Texts.Length; i++)
            {
                string told = Text(n.Texts[i], n.Key), does = Card(spell.ForEnemies(i + 1));
                if (Ruled.TryGetValue($"{n.Key} for {i + 1}", out var ruled))
                {
                    if (does != ruled) wrong.Add($"{n.Key} for {i + 1}\n  ruled {ruled}\n  does {does}");
                    continue;
                }
                // A card that hits nobody has no "before the hit".
                if (string.Join(";", told.Replace("upgrade @caster", "upgrade").Split(" > ").SelectMany(x => x.Split(" ; ")).Order(StringComparer.Ordinal)) != string.Join(";", does.Split(" > ").SelectMany(x => x.Split(" ; ")).Order(StringComparer.Ordinal))
                    || told.Split(" > ")[0] != does.Split(" > ")[0] && !n.Texts[i].Contains("upgrade")) wrong.Add($"{n.Key} for {i + 1}\n  told {told}\n  does {does}");
            }
            string cost = string.Concat(spell.PipCost, string.Concat(spell.SchoolPips.Select(p => " " + p)));
            if (cost != (n.Cost == "=" ? string.Concat(card.PipCost, string.Concat(card.SchoolPips.Select(p => " " + p))) : n.Cost)) wrong.Add($"{n.Key} costs {cost}");
            string level = !spell.AllowedInPvP ? "NO" : (spell.PvPLevel?.ToString() ?? "-") + (spell.UsedUp ? "x1" : "");
            if (level != (n.Level == "NO" && spell.Mode != TargetMode.AllEnemies ? "-" : n.Level)) wrong.Add($"{n.Key} has the level {level}");
            bool picks = n.Texts[0].Contains("@picked");
            var mode = n.Texts[0].Contains("@pickedAllies") ? TargetMode.SelectedAllies : picks ? TargetMode.SelectedEnemies : n.Texts[0].Contains("@allEnemies") ? TargetMode.AllEnemies
                : n.Texts[0].Contains("@ally") ? TargetMode.SelfOrAlly : n.Texts[0].StartsWith("minion") ? TargetMode.Self : TargetMode.SingleEnemy;
            if (spell.Mode != mode || (spell.Shares.Count == 3) != picks) wrong.Add($"{n.Key} is cast on {spell.Mode}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong\n" + string.Join("\n", wrong.Take(12)));
    }

    [Fact]
    public void A_version_is_its_card_with_other_numbers()
    {
        Assert.Equal((203, 68), (Versions.GroupBy(v => v.VersionOf).Count(g => g.Count() == 1), Versions.GroupBy(v => v.VersionOf).Count(g => g.Count() == 2)));
        Assert.Equal([53, 49, 45, 49, 48, 48, 47], Schools.Select(s => Versions.Count(v => v.SchoolId == s)));
        Assert.Equal(Pack.Spells.Skip(788).Take(Versions.Count()), Versions);       // after the cards, so what was saved before still finds its cards
        Assert.All(Pack.Spells.Skip(788 + Versions.Count()), s => Assert.True(s.ItemOnly, s.Id));       // C7: only the item-only spells come after them
        foreach (var v in Versions)
        {
            var card = Pack.Spell(v.VersionOf!);
            Assert.Null(card.VersionOf);
            Assert.Equal((card.Id + "." + v.Version!.ToLowerInvariant(), card.Name, card.SchoolId, card.Accuracy, card.MaxCopies, card.ShadowPips, card.Fusion), (v.Id, v.Name, v.SchoolId, v.Accuracy, v.MaxCopies, v.ShadowPips, v.Fusion));
            Assert.Equal(card.ShadowPips > 0, v.CasterEffects.Any(e => e is PactEffect));
            if (v.CasterEffects.OfType<PactEffect>().SingleOrDefault() is { } pact) Assert.Contains(pact, card.Effects.Concat(card.CasterEffects));
            Assert.True(v.AllowedInPvE);
        }
        Assert.Equal(new[] { "B" }.Concat(["B", "C"]), new[] { 1, 2 }.SelectMany(n => Versions.GroupBy(v => v.VersionOf).First(g => g.Count() == n).Select(v => v.Version!)));
    }
}
