using ArcanaDuel.Render.Windowing;
using Xunit;

namespace ArcanaDuel.Render.Tests;

/// <summary>The mouse that is hidden and held in its place while it turns the view: what it was moved goes on without an end, the pointer itself stays.</summary>
public sealed class HeldPointerTests
{
    [Fact]
    public void What_it_is_moved_adds_up_although_the_pointer_is_put_back()
    {
        var held = new HeldPointer(500, 300);
        Assert.Equal((520, 290), held.Moved(520, 290));
        Assert.Equal((540, 280), held.Moved(520, 290));          // it stood at 500 300 again and was moved the same way
        Assert.Null(held.Moved(500, 300));
        for (int i = 0; i < 100; i++) held.Moved(560, 300);
        Assert.Equal((6600, 280), held.Moved(560, 300));         // far beyond every screen
        Assert.Equal((500, 300), held.At);
    }
}
