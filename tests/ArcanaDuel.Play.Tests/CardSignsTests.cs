using System.Text.RegularExpressions;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>The short text of a card, with signs in place of words. Written by hand after the way the spell cards of the screenshots say it.</summary>
public class CardSignsTests
{
    private static readonly string[] Fire = { "fire" }, Ice = { "ice" };

    private static string Say(Spell s) => string.Join(" | ", CardSigns.Lines(s)).Replace(' ', ' ').Replace(Minus, "-").Replace(EnDash, "-");

    private static Spell One(params SpellEffect[] effects) => On(TargetMode.SingleEnemy, effects);

    private static Spell On(TargetMode mode, params SpellEffect[] effects) => Make("x", "X", "fire", 3, 1.0, mode, effects);

    [Fact]
    public void Hits_heals_and_what_goes_on_over_time()
    {
        Assert.Equal("785-885 {fire}{damage} | 435 {fire}{dot} (3{round})", Say(One(new DamageEffect(785, 885), new DotEffect(145, 3))));
        Assert.Equal("300 {ice}{bomb} (5{round})", Say(One(DotEffect.After(300, 5) with { School = "ice" })));
        Assert.Equal("2 × 465 {fire}{dot} (5{round})", Say(One(new DotEffect(93, 5), new DotEffect(93, 5))));
        Assert.Equal("500 {fire}{drain}", Say(One(new DamageEffect(500) { DrainPercent = 0.5 })));
        Assert.Equal("500 {fire}{drain} (75%)", Say(One(new DamageEffect(500) { DrainPercent = 0.75 })));
        Assert.Equal("{friends}: 400 {heal} | 420 {hot} (3{round})", Say(On(TargetMode.AllAllies, new HealEffect(400), new HotEffect(140, 3))));
        Assert.Equal("{enemies}: 80 {fire}{damage} per {pip}", Say(On(TargetMode.AllEnemies, new DamageEffect(80)) with { IsX = true }));
    }

    [Fact]
    public void Hits_of_several_schools_share_their_number()
    {
        DamageEffect Hit(int n, string? school) => new(n) { School = school };
        Assert.Equal("290 {myth}{damage} + {life}{damage} + {fire}{damage}", Say(One(Hit(290, "myth"), Hit(290, "life"), Hit(290, null))));
        Assert.Equal("50 {fire}{damage} | 530 {fire}{damage}", Say(One(Hit(50, null), Hit(530, null))));
        Assert.Equal("145 {fire}{damage} ×3", Say(One(Hit(145, null), Hit(145, null), Hit(145, null))));
        Assert.Equal("410 {ice}{damage}, 495 {fire}{damage} or 620 {storm}{damage}", Say(One(Hit(410, "ice") with { Or = new[] { Hit(495, null), Hit(620, "storm") } })));
        Assert.Equal("10, 100 or 1000 {fire}{damage}", Say(One(Hit(10, null) with { Or = new[] { Hit(100, null), Hit(1000, null) } })));
        Assert.Equal("425 {life}{damage}, {myth}{damage} or {death}{damage}", Say(One(Hit(425, "life") with { Or = new[] { Hit(425, "myth"), Hit(425, "death") } })));
        Assert.Equal("665 {random}{damage}", Say(One(Hit(665, Spell.RandomSchool))));
    }

    [Fact]
    public void Blades_traps_and_the_like()
    {
        Assert.Equal("+35% {fire}{blade}", Say(On(TargetMode.SelfOrAlly, new BladeEffect(0.35, Fire))));
        Assert.Equal("+25% {blade}", Say(On(TargetMode.SelfOrAlly, new BladeEffect(0.25))));
        Assert.Equal("+40% {fire}{trap} ×3", Say(One(new TrapEffect(0.4, Fire), new TrapEffect(0.4, Fire), new TrapEffect(0.4, Fire))));
        Assert.Equal("+40% {fire}{dot}{trap}", Say(One(new TrapEffect(0.4, Fire) { OverTimeOnly = true })));
        Assert.Equal("-50% {fire}{shield} {ice}{shield}", Say(On(TargetMode.SelfOrAlly, new ShieldEffect(0.5, Fire), new ShieldEffect(0.5, Ice))));
        Assert.Equal("-35% {fire}{weakness}", Say(One(new WeaknessEffect(0.35, Fire))));
        Assert.Equal("-40% {accuracy}{hex}", Say(One(new CharmEffect(Stat.Accuracy, -0.4))));
        Assert.Equal("520 {fire}{damage} | {self}: +10% {fire}{pierce}{charm}",
            Say(One(new DamageEffect(520)) with { CasterEffects = new SpellEffect[] { new CharmEffect(Stat.Pierce, 0.1, Fire) } }));
        Assert.Equal("-60% {heal}{crack}", Say(One(new HealWardEffect(-0.6))));
        Assert.Equal("+35% your {schools}{trap}", Say(One(new TrapEffect(0.35, new[] { Spell.CasterSchool }))));
        Assert.Equal("-30% their {schools}{weakness}", Say(One(new WeaknessEffect(0.3, new[] { Spell.TargetSchool }))));
        Assert.Equal("-45% (-50% {balance}) their {schools}{weakness}", Say(One(new WeaknessEffect(0.45, new[] { Spell.TargetSchool }) { OnBalance = 0.5 })));
    }

    [Fact]
    public void Auras_and_globals()
    {
        var aura = new AuraEffect(new Modifier[] { new(Stat.Damage, 0.25, "storm"), new(Stat.Accuracy, 0.05), new(Stat.Damage, 0.1, "myth", true) }, 4);
        Assert.Equal("+25% {out}{storm}{damage}, +5% {accuracy}, +10% {in}{myth}{damage} (4{round})", Say(On(TargetMode.Self, aura)));
        Assert.Equal("390 {fire}{damage} | {badaura} -25% {out}{damage} (4{round})", Say(One(new DamageEffect(390), new AuraEffect(new Modifier[] { new(Stat.Damage, -0.25) }, 4))));
        Assert.Equal("120 {fire}{damage} | {self}: {global} +25% {out}{fire}{damage}",
            Say(One(new DamageEffect(120)) with { CasterEffects = new SpellEffect[] { new GlobalEffect(new Modifier[] { new(Stat.Damage, 0.25, "fire") }) } }));
        Assert.Equal("+25% {out}{fire}{damage}, -50% {in}{heal}", Say(On(TargetMode.Self, new GlobalEffect(new Modifier[] { new(Stat.Damage, 0.25, "fire"), new(Stat.Healing, -0.5, null, true) }))));
    }

    [Fact]
    public void Prisms_dispels_and_what_is_taken_away_or_handed_on()
    {
        Assert.Equal("Convert {fire}{damage} to {ice}{damage}", Say(One(new PrismEffect("fire", "ice"))));
        Assert.Equal("Convert {fire}{damage} to {random}{damage} {charm}", Say(One(new PrismEffect("fire", Spell.RandomSchool, IsCharm: true))));
        Assert.Equal("400 {absorb}", Say(On(TargetMode.SelfOrAlly, new AbsorbEffect(400))));
        Assert.Equal("Dispel {fire} {ice}", Say(One(new CounterEffect("fire"), new CounterEffect("ice"))));
        Assert.Equal("Detonate 3 {dot} 125%", Say(One(new DetonateEffect(3, 1.25))));
        Assert.Equal("Steal {ward} | Push {crack} as {ice}{trap} | Remove 2 {charm} | Remove all {ward}", Say(One(new StealEffect(Hanging.Ward, 1), new PushEffect(Hanging.Ward) { School = "ice" },
            new DispelEffect(DispelKind.Charm), new DispelEffect(DispelKind.Charm), new DispelEffect(DispelKind.Ward, DispelReach.AllHelpful))));
        Assert.Equal("Remove {hex} | Shorten {dot} -1{round} | Extend 2 {hot} +3{round}", Say(One(new CleanseEffect(Hanging.Charm), new ShortenEffect(), new LengthenEffect(true, 2, 3))));
        Assert.Equal("-2 {pip} | Stun (1{round}) | 2 {stunblock}", Say(One(new PipsEffect(-2), new StunEffect(), new StunBlockEffect(2))));
        Assert.Equal("Turn 3 {schools}{blade} to {blade}", Say(On(TargetMode.SelfOrAlly, new OpenBladesEffect(3))));
    }

    [Fact]
    public void What_lands_on_everybody_first_is_the_first_line()
    {
        var sea = One(new DamageEffect(445, 505)) with { Also = new[] { new SpellPart(TargetMode.AllEnemies, new SpellEffect[] { new TrapEffect(0.3, Fire) }) { First = true } } };
        Assert.Equal("{enemies}: +30% {fire}{trap} | {enemy}: 445-505 {fire}{damage}", Say(sea));
        Assert.Equal(new[] { "First every enemy: +30% to the next Fire hit they take", $"445{EnDash}505 damage" }, CardText.For(sea).Lines.Select(l => l.Text));
    }

    [Fact]
    public void Trades_and_stronger_versions()
    {
        static Need N(Thing what, int count = 1, bool mine = false, Taking taking = Taking.Them, bool atMost = false) => new(what, count, mine) { Taking = taking, AtMost = atMost };
        Assert.Equal("475 {fire}{damage} | 2× Clear {ward} → 105 {fire}{dot} (3{round})",
            Say(One(new DamageEffect(475), new TradeEffect(new[] { N(Thing.HelpfulWard) }, 2, new SpellEffect[] { new DotEffect(35, 3) }))));
        Assert.Equal("Clear {dot} → {self}: +35% {fire}{blade}",
            Say(On(TargetMode.SelfOrAlly, new TradeEffect(new[] { N(Thing.DamageOverTime) }, 1, new SpellEffect[] { new BladeEffect(0.35, Fire) }) { ToCaster = true })));
        Assert.Equal("+40% {trap} per {hex}{self} (max 2)",
            Say(One(new TradeEffect(new[] { N(Thing.HarmfulCharm, 1, true, Taking.Nothing) }, 2, new SpellEffect[] { new TrapEffect(0.4) }))));
        Assert.Equal("{self}: Clear {charm} & {dot} → +7 {pip}",
            Say(On(TargetMode.Self, new TradeEffect(new[] { N(Thing.HelpfulCharm), N(Thing.DamageOverTime) }, 1, new SpellEffect[] { new PipsEffect(7) }))));
        Assert.Equal("if {dot}{self} → +55% {trap}",
            Say(One(new TradeEffect(new[] { N(Thing.DamageOverTime, 1, true, Taking.Nothing) }, 1, new SpellEffect[] { new TrapEffect(0.55) }))));
        Assert.Equal("Remove {hex}{self} | 690 {fire}{damage}",
            Say(One(new TradeEffect(new[] { N(Thing.HarmfulCharm, 1, true) }, 1, Array.Empty<SpellEffect>()), new DamageEffect(690))));

        Spell Or(Better b) => One(new DamageEffect(900)) with { Better = b };
        Assert.Equal("900 {fire}{damage} | or Clear 4 {ward} → 1680 {fire}{damage}", Say(Or(new(new[] { N(Thing.HelpfulWard, 4) }, new SpellEffect[] { new DamageEffect(1680) }))));
        Assert.Equal("900 {fire}{damage} | or Clear 6+ {crack} → 1680 {fire}{damage}", Say(Or(new(new[] { N(Thing.HarmfulWard, 6, false, Taking.All) }, new SpellEffect[] { new DamageEffect(1680) }))));
        var each = new Better(new[] { N(Thing.HelpfulCharm, 2) }, new SpellEffect[] { new DamageEffect(590), new DamageEffect(590) { School = "ice" } });
        Assert.Equal("245 {fire}{damage} + {ice}{damage} | or Clear 2 {charm} → 590 each", Say(One(new DamageEffect(245), new DamageEffect(245) { School = "ice" }) with { Better = each }));
        Assert.Equal("245 {fire}{damage} + {life}{damage} | or Clear 2 {charm} → 590 {fire}{damage} + {ice}{damage}",
            Say(One(new DamageEffect(245), new DamageEffect(245) { School = "life" }) with { Better = each }));
        Assert.Equal("900 {fire}{damage} | or if no {charm}{enemy} → 2800 {fire}{damage}",
            Say(Or(new(new[] { N(Thing.HelpfulCharm, 0, false, Taking.Nothing, true) }, new SpellEffect[] { new DamageEffect(2800) }))));
        Assert.Equal("900 {fire}{damage} | or if {heal} ≤ 33% {self}/{enemy} → 1700 {fire}{damage}", Say(Or(new(new[] { N(Thing.Health, 33, true, Taking.Nothing, true),
            N(Thing.Health, 33, false, Taking.Nothing, true) }, new SpellEffect[] { new DamageEffect(1700) }) { One = true })));
    }

    [Fact]
    public void Who_else_it_lands_on()
    {
        Assert.Equal("785 {fire}{damage} | {enemies}: 330 {fire}{damage}",
            Say(One(new DamageEffect(785)) with { Also = new[] { new SpellPart(TargetMode.AllEnemies, new SpellEffect[] { new DamageEffect(330) }) } }));
        Assert.Equal("{self}: 250 {fire}{damage} | {friends}: 700 {heal}", Say(On(TargetMode.AllAllies, new HealEffect(700)) with { SelfHits = new[] { new DamageEffect(250) } }));
        Assert.Equal("{self}: 250 {fire}{damage} | then 700 {heal}", Say(On(TargetMode.SelfOrAlly, new HealEffect(700)) with { SelfHits = new[] { new DamageEffect(250) } }));
        Assert.Equal("{self}: 250 {fire}{damage} | {enemy}: 700 {fire}{damage}", Say(One(new DamageEffect(700)) with { SelfHits = new[] { new DamageEffect(250) } }));
    }

    [Fact]
    public void Every_card_of_the_game_has_short_lines_and_every_sign_is_explained()
    {
        var known = CardSigns.Legend.Select(l => l.Sign).ToHashSet();
        Assert.Equal(known.Count, CardSigns.Legend.Count);
        Assert.All(CardSigns.Legend, l => Assert.Matches("^[A-Z][^.]+$", l.Meaning));
        var schools = SampleContent.StarterPack.Schools.Select(s => s.Id).ToHashSet();
        var used = new HashSet<string>();
        int shorter = 0;
        foreach (var spell in SampleContent.StarterPack.Spells)
        {
            var lines = CardSigns.Lines(spell);
            Assert.NotEmpty(lines);
            Assert.True(lines.Count <= 6, $"{spell.Name}: {Say(spell)}");
            foreach (Match m in Regex.Matches(string.Join(" ", lines), @"\{([^}]*)\}"))
            {
                Assert.True(known.Contains(m.Groups[1].Value) || schools.Contains(m.Groups[1].Value), $"{spell.Name}: {m.Value}");
                used.Add(m.Groups[1].Value);
            }
            string bare = Regex.Replace(string.Join(" ", lines), @"\{[^}]*\}", "##");
            if (bare.Length < string.Join(" ", CardText.LineTexts(spell)).Length) shorter++;
        }
        Assert.Empty(known.Except(used));                                                    // nothing in the list that no card shows
        Assert.True(shorter > SampleContent.StarterPack.Spells.Count * 0.95, $"{shorter}");
    }
}
