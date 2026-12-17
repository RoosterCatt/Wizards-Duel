using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Cards on one to four picked enemies, as a screen and the other computers see them.</summary>
public sealed class SplitPlayTests
{
    private static readonly Seat Me = new(0, 0), A = new(1, 0), B = new(1, 1), C = new(1, 2);
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell Genie => Pack.Spell("death.genie-with-fine-print");

    private static DuelSession Start(int mine = 1, int theirs = 3)
    {
        var deck = DeckRules.New("mine", "Mine", "death") with { Cards = [new DeckCard("death.genie-with-fine-print", 4), new DeckCard("death.dull-scythe", 3)] };
        return DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvPAlternating, 1,
            Enumerable.Range(0, mine).Select(i => i == 0 ? new SeatPlan("death", "You") { Deck = deck } : new SeatPlan("fire", Difficulty: Difficulty.Easy)).ToArray(),
            Enumerable.Range(0, theirs).Select(_ => new SeatPlan("ice", Difficulty: Difficulty.Easy)).ToArray()) { Level = 130 }, Me, null);
    }

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
        return seen;
    }

    private static DuelStep.Cast NextLandedCast(DuelSession s, IReadOnlyList<Seat> on)
    {
        for (int i = 0; i < 30; i++)
        {
            while (!s.View.Hand.Any(c => c.Spell.Id == Genie.Id && c.CanPay)) { Assert.True(s.Pass().Accepted); ToChoice(s); }
            Assert.True(s.CastOn(s.View.Hand.First(c => c.Spell.Id == Genie.Id).Id, on).Accepted);
            if (ToChoice(s).OfType<DuelStep.Cast>().First(c => c.Caster == Me) is { Outcome: CastOutcome.Resolved } landed) return landed;
        }
        throw new InvalidOperationException("always fizzled");
    }

    [Fact]
    public void Picked_enemies_are_hit_and_nobody_else()
    {
        using var s = Start();
        ToChoice(s);
        var cast = NextLandedCast(s, [C, A]);
        Assert.Equal([A, C], cast.Hits.Select(h => h.Target));
        Assert.Equal([255, 255], cast.Spell.Effects.Concat(cast.Spell.Effects).OfType<DamageEffect>().Select(d => d.Min));      // the step says what it was for two
        s.Flee();
    }

    [Fact]
    public void One_seat_is_enough()
    {
        using var s = Start();
        ToChoice(s);
        Assert.Equal([B], NextLandedCast(s, [B]).Hits.Select(h => h.Target));
        s.Flee();
    }

    [Fact]
    public void What_makes_no_sense_is_refused()
    {
        using var s = Start(mine: 2);
        ToChoice(s);
        while (!s.View.Hand.Any(c => c.Spell.Id == Genie.Id && c.CanPay)) { s.Pass(); ToChoice(s); }
        int id = s.View.Hand.First(c => c.Spell.Id == Genie.Id).Id;
        foreach (var picked in new Seat[][] { [], [Me], [A, new(0, 1)], [A, A], [A, new(1, 3)], [new(7, 9)], [A, B, C, A, B], Enumerable.Repeat(A, 5000).ToArray() })
            Assert.Equal("Choose one or more living enemies.", s.CastOn(id, picked).Reason);
        Assert.Equal("Choose one or more living enemies.", s.Cast(id, null).Reason);
        Assert.True(s.IsChoosing);
        Assert.True(s.Cast(id, A).Accepted);                // the old way: one
        s.Flee();
    }

    [Fact]
    public void A_list_for_a_card_with_one_target_is_refused()
    {
        using var s = Start();
        ToChoice(s);
        int id = s.View.Hand.First(c => c.Spell.Id == "death.dull-scythe").Id;
        Assert.False(s.CastOn(id, [A, B]).Accepted);
        s.Flee();
    }

    [Fact]
    public void It_goes_over_the_line()
    {
        var sent = new NetMessage.Choice(3, Me, new SeatChoice(ChoiceKind.Cast, 12, Targets: [C, A]));
        var got = Assert.IsType<NetMessage.Choice>(NetMessage.Parse(sent.ToLine()));
        Assert.Equal([C, A], got.What.Targets!);
        Assert.Equal(sent.What with { Targets = null }, got.What with { Targets = null });
        Assert.Null(Assert.IsType<NetMessage.Choice>(NetMessage.Parse(new NetMessage.Choice(3, Me, new SeatChoice(ChoiceKind.Pass)).ToLine())).What.Targets);
    }

    // ---- aiming ----

    [Fact]
    public void Several_may_be_picked_among_the_living_enemies()
    {
        var view = View([Wiz(0, 0, "You", player: true), Wiz(0, 1, "Friend"), Wiz(1, 0, "X"), Wiz(1, 1, "Y", down: true), Wiz(1, 2, "Z")]);
        var o = Targeting.For(view, Genie);
        Assert.True(o is { NeedsChoice: true, Several: true });
        Assert.Equal([A, C], o.Choices);
        Assert.True(Targeting.IsLegal(view, Genie, A));
        Assert.False(Targeting.IsLegal(view, Genie, B));
        Assert.False(Targeting.IsLegal(view, Genie, null));
        Assert.False(Targeting.For(view, Pack.Spell("fire.cinder-strike")).Several);
    }

    [Theory]
    [InlineData(1, 340)]
    [InlineData(2, 255)]
    [InlineData(3, 190)]
    [InlineData(4, 140)]
    public void The_preview_knows_for_how_many_it_is(int picked, int damage)
    {
        var view = View([Wiz(0, 0, "You", player: true), Wiz(1, 0, "X"), Wiz(1, 1, "Y"), Wiz(1, 2, "Z"), Wiz(1, 3, "W")]);
        var preview = AttackPreview.For(view, Genie, A, enemies: picked)!;
        Assert.Equal(damage, Assert.Single(preview.Hits).Min);
        Assert.Equal(picked == 1 ? "Base damage 340" : $"Base damage {damage} to each of {picked}", preview.Lines[0]);
    }

    // ---- texts ----

    [Theory]
    [InlineData("death.genie-with-fine-print", "{picked}: 340/255/190/140 {death}{damage}")]
    [InlineData("ice.who-left-the-freezer-open", "{picked}: 200/145/110/85 {ice}{damage}|+60/50/40/35% {ice}{trap}")]
    [InlineData("fire.overzealous-kebab-chef", "{picked}: 220/165/125/95 {fire}{damage}|{self}: 420/315/235/175 {hot} (3{round})")]
    [InlineData("myth.snake-with-stage-fright", "{picked} 1: 2 × 225 {myth}{dot} (3{round})|{picked} 2/3/4: 335/250/190 {myth}{dot} (3{round})")]
    [InlineData("ice.auditor-in-the-freezer", "{picked}: 575/385/325/240 {ice}{damage}|{self}: −55% {shield} per {charm}{enemy} (max 5)")]
    [InlineData("life.leaf-blower-at-dawn", "{picked}: 595/445/335/250 {life}{damage}|or Clear {dot} & {hot}{self} → 1385/1140/960/825 {life}{damage}")]
    [InlineData("storm.bats-in-the-greenhouse", "{picked}: 750/570/425/260 {storm}{damage}|3× Clear {charm}{self} → −30/25/20/20% {weakness}")]
    public void Signs(string id, string expected) => Assert.Equal(expected, string.Join('|', CardSigns.Lines(Pack.Spell(id))).Replace(' ', ' '));

    [Theory]
    [InlineData("death.genie-with-fine-print", "340/255/190/140 damage")]
    [InlineData("balance.worm-in-the-sandbox", "250/180/135/105 damage|+35/30/25/20% to the next hit they take")]
    [InlineData("myth.snake-with-stage-fright", "For one enemy: 2 × 225 damage over 3 rounds|For each of two, three, or four: 335/250/190 damage over 3 rounds")]
    public void Words(string id, string expected)
    {
        var info = CardText.For(Pack.Spell(id));
        Assert.Equal("Attack on 1 to 4 enemies you pick", info.Kind);
        var lines = info.Lines.Select(l => l.Text).ToList();
        if (lines[^1] == "The first number is for one enemy, the others are for each of two, three, and four") lines.RemoveAt(lines.Count - 1);
        else Assert.StartsWith("For one enemy", lines[0]);
        Assert.Equal(expected, string.Join('|', lines));
    }

    [Fact]
    public void A_card_that_landed_says_only_what_it_was()
    {
        Assert.Equal("190 {death}{damage}", string.Join('|', CardSigns.Lines(Genie.ForEnemies(3))).Replace(' ', ' '));
        Assert.Equal(["190 damage"], CardText.LineTexts(Genie.ForEnemies(3)));
    }

    [Fact]
    public void An_enchant_shows_in_every_number()
    {
        var strong = new EnchantEffect { Damage = 100 }.On(Genie)!;
        Assert.Equal("{picked}: 440/305/223/165 {death}{damage}", CardSigns.Lines(strong)[0].Replace(' ', ' '));
    }
}
