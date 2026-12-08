using ArcanaDuel.App.Logic;

namespace ArcanaDuel.Play.Tests;

/// <summary>Our own capitals for the plates and buttons.</summary>
public class LettersTests
{
    [Fact]
    public void They_write_every_name_number_and_button_of_a_duel()
    {
        foreach (string text in new[] { "Pass", "Draw", "Flee", "Cancel", "Cast on 4", "6,400/6,400", "Cardboard Robot" }) Assert.True(Letters.CanWrite(text), text);
        foreach (var wizard in Views.Pack.Characters) Assert.True(Letters.CanWrite(wizard.Build.Name), wizard.Build.Name);
        Assert.False(Letters.CanWrite("Ωmega"));        // then the font of the computer writes it
    }
}
