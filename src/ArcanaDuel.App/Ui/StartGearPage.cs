using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The starting gear bought with points for a new run: one piece of up to three to take (<see cref="RunBank.GearPieces"/>). The page asks; the window puts the piece on
/// (<see cref="RunBank.WearStartGear"/>).</summary>
internal sealed class StartGearPage : Grid
{
    /// <summary>The id of the piece taken.</summary>
    public event Action<string>? Taken;
    public event Action? Closed;

    public StartGearPage(Run run, IReadOnlyList<string> pieces, ContentPack pack)
    {
        Pieces = pieces;
        if (NewLook.On)
        {
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            PaperView.Fill(this, PageGrounds.OfRun(RunBankText.GearName), p => RunGifts.StartGear(p, new Traveller(run, pack, null), pieces.Select(pack.GearById).ToArray(),
                piece => RunGear.WornFor(run, pack, piece), i => Taken?.Invoke(pieces[i])));
            return;
        }
        var tiles = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < pieces.Count; i++)
        {
            string id = pieces[i];
            var piece = pack.GearById(id);
            var take = PageParts.Button("Take", $"StartGear_{i}", () => Taken?.Invoke(id));
            take.FontSize = 17;
            take.Padding = new Thickness(20, 4, 20, 5);
            var tile = RunParts.GearTile(piece, pack, take, lines: 9, width: 240, text: 1.2);
            RunParts.GearTip(tile, piece, pack, RunGear.WornFor(run, pack, piece));
            tiles.Children.Add(tile);
        }
        RunParts.Rows(this, RunParts.Head(RunBankText.GearName, null),
            RunParts.Standard(run, pack, EventKind.Treasure, RunBankText.GearName, "Take one piece. Your wizard puts it on at once.", tiles), PageGrounds.OfRun(RunBankText.GearName));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    /// <summary>The pieces on offer (ids), in order.</summary>
    internal IReadOnlyList<string> Pieces { get; }
}
