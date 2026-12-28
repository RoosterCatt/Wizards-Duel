using System;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit;

namespace ArcanaDuel.Render.Tests.Windowing;

/// <summary>A laptop without OpenGL 4.5 (user, 2026-12-26: "could not start ... failed to create a 4.5 core context"). The game needs no more than 3.3.</summary>
public sealed class OlderCardTests
{
    private static byte[] Drawn() => Draw2DSurface.RenderRgba(64, 64, c => { c.FillRoundedRect(new RectF(4, 4, 56, 56), 12, new ColorF(.8f, .2f, .35f, 1f)); c.FillEllipse(32, 32, 14, 9, new ColorF(.1f, .85f, .2f, 1f)); });

    [Fact]
    public void A_card_without_4_5_gets_3_3_and_draws_the_same()
    {
        byte[] newest = Drawn();
        byte[]? older = null;
        string version = "";
        var thread = new System.Threading.Thread(() =>          // a thread of its own, or the kept context of the first picture would be used
        {
            GlContext.Lacks = v => v.Major > 3;
            using (var context = new GlContext(debug: false)) version = context.VersionString;
            older = Drawn();
        });
        thread.Start();
        thread.Join();
        Assert.StartsWith("3.3", version);
        Assert.Equal(newest, older);
    }

    [Fact]
    public void A_card_that_is_too_old_is_named_in_the_message()
    {
        Exception? told = null;
        var thread = new System.Threading.Thread(() =>
        {
            GlContext.Lacks = _ => true;
            told = Record.Exception(() => new GlContext(debug: false));
        });
        thread.Start();
        thread.Join();
        var error = Assert.IsType<InvalidOperationException>(told);
        Assert.Contains("OpenGL 3.3 is needed", error.Message);
        Assert.Contains("This computer has", error.Message);          // the card, and the version it can do
        Assert.Contains("driver", error.Message);
    }

    [Theory]
    [InlineData("glDebugMessageCallback", false)]          // only from 4.3 on, and only for our own tests
    [InlineData("glDebugMessageControl", false)]
    [InlineData("glDrawArrays", true)]
    public void Only_what_the_game_draws_with_has_to_be_there(string name, bool needed)
    {
        var missing = Record.Exception(() => ArcanaDuel.Render.Gl.Gl.Find(_ => 0, name));
        Assert.Equal(needed, missing is not null);
    }
}
