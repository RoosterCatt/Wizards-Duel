using System;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>[0.8.4.4, task 6.3] The gearsets, opened from the decks. The Gl2D twin of the WPF <c>MainWindow.GearSets</c>.</summary>
public sealed partial class AppRouter
{
    /// <param name="back">Where the deck page goes back to.</param>
    private void ShowGearSets(string school, int level, Action back)
    {
        if (player is not null) player = CareerGear.RecordFound(players, players.Find(player.Name) ?? player, Careers);          // a run or a career may have found gear since
        var page = new GearSetPage(players, player, GearSets.PackFor(SoloPack, RunPack), school, level);
        page.Changed += now => player = now;
        page.Closed += () => ShowDecks(page.Editor.DuelSchool, level, back);
        Show(page);
    }
}
