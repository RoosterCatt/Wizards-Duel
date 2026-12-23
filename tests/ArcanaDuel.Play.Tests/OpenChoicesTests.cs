using ArcanaDuel.Content;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[2026-12-22] What a player did that the host has not answered yet.</summary>
public sealed class OpenChoicesTests
{
    private static OpenChoice Sell(string id) => new(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + id);

    [Fact]
    public void What_the_host_answers_is_open_no_more()
    {
        var open = new OpenChoices();
        Assert.True(open.Add(Sell("a")));
        Assert.True(open.Add(Sell("b")));
        Assert.True(open.Add(Sell("c")));
        open.Take(Sell("b"));
        Assert.Equal(new[] { Sell("c") }, open.Open);           // the host goes in order: it left "a" out
        open.Take(Sell("x"));                                   // CONTROL: not one of these
        Assert.Equal(new[] { Sell("c") }, open.Open);
        Assert.Equal(2, open.Answered);
    }

    [Fact]
    public void The_same_click_twice_is_one_and_nothing_is_taken_when_the_host_is_silent()
    {
        var open = new OpenChoices();
        Assert.True(open.Add(Sell("a")));
        Assert.False(open.Add(Sell("a")));
        Assert.False(open.IsLate);
        Thread.Sleep(OpenChoices.Patience + TimeSpan.FromMilliseconds(50));
        Assert.True(open.IsLate);
        Assert.False(open.Add(Sell("b")));
        open.Take(Sell("a"));
        Assert.False(open.IsLate);
        Assert.True(open.Add(Sell("a")));                       // the next one of the same kind
    }

    [Fact]
    public void Only_what_does_no_harm_twice_goes_again()
    {
        var again = Enum.GetValues<RogueChoiceKind>().Where(k => new OpenChoice(k, "").CanGoAgain);
        Assert.Equal(new[] { RogueChoiceKind.Deck, RogueChoiceKind.ItemCards, RogueChoiceKind.SeenCards }, again);
    }

    [Fact]
    public void The_words_name_the_thing()
    {
        var pack = SampleContent.StarterPack;
        var gear = pack.Gear[0];
        var spell = pack.Spells.First(s => s.GoesInDecks);
        Assert.Equal($"the change to your deck, the sale of {gear.Name} and the purchase of {spell.Name}", OpenChoice.List(new OpenChoice[]
        {
            new(RogueChoiceKind.Deck, "{}"), new(RogueChoiceKind.SeenCards, ""), new(RogueChoiceKind.ItemCards, ""), Sell(gear.Id), new(RogueChoiceKind.Bazaar, RogueSession.BazaarBuy + spell.Id),
        }, pack));
        Assert.Equal("", OpenChoice.List(Array.Empty<OpenChoice>(), pack));
    }
}
