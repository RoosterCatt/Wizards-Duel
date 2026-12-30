using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.App.Ui;

/// <summary>[0.8.4.4, task 6.3] The gearsets, opened from the decks.</summary>
internal sealed partial class MainWindow
{
    /// <param name="back">Where the deck page goes back to.</param>
    private void ShowGearSets(string school, int level, Action back)
    {
        if (_player is not null) _player = CareerGear.RecordFound(_players, _players.Find(_player.Name) ?? _player, Careers);          // a run or a career may have found gear since
        var page = new GearSetPage(_players, _player, GearSets.PackFor(SoloPack, RunPack), school, level);
        page.Changed += player => _player = player;
        page.Closed += () => ShowDecks(page.Editor.DuelSchool, level, back);
        Content = page;
    }
}
