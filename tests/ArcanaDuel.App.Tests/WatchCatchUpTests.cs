using System.Windows.Threading;
using ArcanaDuel.App.Sound;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Item 9 (user, 0.8.4.1): a spectator joins at the newest point. The duel screen fast-forwards the backlog with no animation, once,
/// at watch start, then paces normally. Screen-side only — no engine/determinism change. Each test names its control.
/// </summary>
public sealed class WatchCatchUpTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Replay RecordDuel(int seed)
    {
        using var live = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = seed, Difficulty = Difficulty.Easy });
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(25));
        return live.Record("Watched", "test");
    }

    [Fact]
    public void Watching_a_duel_fast_forwards_its_backlog_instead_of_replaying_from_the_start()
    {
        Sta.Run(() =>
        {
            var replay = RecordDuel(7);
            using var session = replay.Play(Pack);              // the whole duel is the backlog
            var screen = new DuelScreen();
            DuelStep.DuelOver? over = null;
            screen.Ended += o => over = o;
            // Normal speed: without catch-up this duel would animate for far longer than the window below.
            screen.Watch(session, PlaySpeed.Normal, "Watched", () => { });
            Sta.Layout(screen, 1280, 720);

            bool finished = Sta.Pump(() => over is not null, TimeSpan.FromSeconds(30));      // it takes 2 to 5 s, and more on a busy computer
            screen.Stop();

            // CONTROL: set `_catchUp` false in Watch (or remove the CatchUp call in Pump) and at Normal speed this will NOT finish in 30 s.
            Assert.True(finished, "the backlog was not fast-forwarded to the end.");
        });
    }

    [Fact]
    public void The_backlog_makes_no_sound()
    {
        // [0.8.4.4, "static"] Hundreds of sounds of a duel's past used to start in one moment. The Gl2D twin was silent already.
        Sta.Run(() =>
        {
            var replay = RecordDuel(7);
            using var session = replay.Play(Pack);
            var screen = new DuelScreen();
            bool over = false;
            screen.Ended += _ => over = true;
            var heard = new List<Sfx>();
            Sounds.Heard = cue => heard.Add(cue.Id.What);
            try
            {
                screen.Watch(session, PlaySpeed.Fast, "Watched", () => { });
                Sta.Layout(screen, 1280, 720);
                Assert.True(Sta.Pump(() => over, TimeSpan.FromSeconds(30)));
            }
            finally { Sounds.Heard = null; screen.Stop(); }
            Assert.DoesNotContain(heard, s => s is Sfx.Cast or Sfx.Impact or Sfx.Pip or Sfx.RoundStart or Sfx.CardDealt);
        });
    }

    [Fact]
    public void A_still_running_duel_is_caught_up_to_the_live_edge_then_left_running()
    {
        Sta.Run(() =>
        {
            var full = RecordDuel(9);
            // Keep only the first half of the human's moves: the watch session resolves them then waits at the live edge.
            int keep = Math.Max(2, full.Moves.Count / 2);
            var partial = full with { Moves = full.Moves.Take(keep).ToArray() };
            using var session = partial.Play(Pack);
            var screen = new DuelScreen();
            DuelStep.DuelOver? over = null;
            screen.Ended += o => over = o;
            screen.Watch(session, PlaySpeed.Normal, "Watched", () => { });
            Sta.Layout(screen, 1280, 720);

            // Let the catch-up run and the screen settle.
            Sta.Pump(() => false, TimeSpan.FromSeconds(2));

            Assert.True(screen.IsWatching);
            Assert.Null(over);                                   // not finished: it stopped at the live edge, still running
            Assert.True(session.IsRunning);
            // It fast-forwarded past the first round rather than sitting at the start.
            Assert.True(session.View.Round >= 2, $"the backlog did not advance (round {session.View.Round}).");
            screen.Stop();
        });
    }
}
