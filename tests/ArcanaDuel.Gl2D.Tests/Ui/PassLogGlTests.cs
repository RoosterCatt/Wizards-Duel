using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>P1 note 11, the Linux game's side: the duel log on the screen says when a wizard passes. A real duel session on a real <see cref="DuelScreen"/> in a host with a clock of
/// hand; the person's pass is the P key, as in the game, and the words are read from the log panel's lines. The Play side (every mode) is <c>PassLogTests</c> in Play.Tests.</summary>
[Collection("GlSounds")]
public sealed class PassLogGlTests
{
    private const int W = 1920, H = 1080;       // wide enough that the log is shown beside the circle (it is hidden under 1500)

    private sealed class Rig : IDisposable
    {
        public readonly DuelScreen Screen = new();
        public readonly UiHost Host = new();
        public readonly DuelSession Session;
        private DateTime now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        public Rig()
        {
            Session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 1, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
            Screen.Clock = () => now;
            Host.Root = Screen;
            Host.Layout(W, H);
            Screen.Begin(Session, PlaySpeed.Instant);
            Host.Layout(W, H);
        }

        public bool RunUntil(Func<bool> done, double seconds = 60)
        {
            var wall = Stopwatch.StartNew();
            while (!done())
            {
                if (wall.Elapsed.TotalSeconds > seconds) return false;
                now = now.AddMilliseconds(17);
                Host.Tick(0.017);
                Host.Layout(W, H);
                if (Screen.ActiveStep is null && !Screen.InputShown) Thread.Sleep(0);
            }
            return true;
        }

        /// <summary>The words of every line of the log panel, spaces taken out (a line is laid out in pieces of words).</summary>
        public string[] Log() => Screen.Log.Lines.Select(l => string.Concat(l.Words.Select(w => w.Text)).Replace(" ", "")).Where(s => s.Length > 0).ToArray();

        public void Dispose()
        {
            Screen.Stop();
            Session.Dispose();
        }
    }

    [Fact]
    public void A_pass_by_the_person_shows_in_the_log_panel_of_the_duel_screen()
    {
        using var rig = new Rig();
        Assert.True(rig.RunUntil(() => rig.Screen.InputShown && rig.Session.IsChoosing), "the duel never asked for the person's choice");
        string said = rig.Session.View.Player.Name.Replace(" ", "") + "passes.";
        Assert.DoesNotContain(rig.Log(), l => l.Contains("passes"));                  // CONTROL: before the pass nothing says it

        rig.Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: 'p'));       // the P key passes
        Assert.True(rig.RunUntil(() => rig.Log().Contains(said)), "the pass never reached the log; the log says: " + string.Join(" | ", rig.Log()));
        Assert.Single(rig.Log(), l => l == said);
    }

    [Fact]
    public void CONTROL_a_cast_shows_the_cast_and_no_pass_line()
    {
        using var rig = new Rig();
        Assert.True(rig.RunUntil(() => rig.Screen.InputShown && rig.Session.IsChoosing), "the duel never asked for the person's choice");
        string name = rig.Session.View.Player.Name.Replace(" ", "");
        var view = rig.Session.View;
        var card = view.Hand.First(h => h.CanPay && !h.Spell.IsEnchant && !h.OnlyForFusing && h.Spell.Mode is TargetMode.SingleEnemy or TargetMode.SelfOrAlly);
        var target = card.Spell.Mode == TargetMode.SingleEnemy ? view.Wizards.First(w => w.Seat.Team == 1).Seat : view.Player.Seat;
        Assert.True(rig.Session.Cast(card.Id, target).Accepted);
        Assert.True(rig.RunUntil(() => rig.Log().Any(l => l.StartsWith(name + "casts"))), "the cast never reached the log: " + string.Join(" | ", rig.Log()));
        Assert.DoesNotContain(rig.Log().Where(l => l.StartsWith(name)), l => l.Contains("passes"));
    }
}
