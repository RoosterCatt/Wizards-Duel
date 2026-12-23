using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.7] When the game tries by itself to come back into a run, and what the page of a lost line says meanwhile.</summary>
public class ReturnTriesTests
{
    private static readonly DateTime T0 = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
    private static ReturnTries Tries(bool coop = false) => new(new KeptPlace { Host = "Zed" }, coop, T0);

    [Fact]
    public void It_tries_five_times_in_the_first_half_minute_and_then_leaves_it_to_the_button()
    {
        var tries = Tries();
        var at = new List<int>();
        for (int s = 0; s <= 120; s++)
        {
            var now = T0.AddSeconds(s);
            if (!tries.IsDue(now)) continue;
            at.Add(s);
            tries.Begin(now);
            Assert.False(tries.IsDue(now.AddMinutes(1)));                       // CONTROL: never two at once
            tries.Failed("Nobody answers.", isOver: false, now);
        }
        Assert.Equal(new[] { 1, 4, 9, 17, 27 }, at);
        Assert.Equal("Nobody answers. Press \"Come back\" to try again.", tries.Status(T0.AddMinutes(3)));
        tries.Begin(T0.AddMinutes(3));                                          // the button works on
        Assert.Equal("Trying to come back...", tries.Status(T0.AddMinutes(3)));
    }

    [Fact]
    public void The_words_say_what_happens_meanwhile_and_an_over_run_is_not_tried_again()
    {
        Assert.EndsWith("In a fight the others wait for you for up to a minute. Then the computer plays your wizard until you are back.", Tries(coop: true).Lead);
        var tries = Tries();
        Assert.Contains("Your own run waits for you", tries.Lead);
        Assert.Equal("The game tries again in 1 s.", tries.Status(T0));
        tries.Begin(T0);
        tries.Failed("The run is over.", isOver: true, T0);
        Assert.Equal(("The run is over", "The run is over.", ""), (tries.Title, tries.Lead, tries.Status(T0)));
        Assert.False(tries.IsDue(T0.AddHours(1)));
    }
}
