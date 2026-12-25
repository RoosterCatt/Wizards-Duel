using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using System;
using System.Collections.Generic;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The starting gear bought with points for a new run: one piece of up to three to take (<see cref="RunBank.GearPieces"/>). The page asks; the router puts the piece on
/// (<see cref="RunBank.WearStartGear"/>). The Gl2D twin of the WPF <c>StartGearPage</c>.</summary>
internal sealed class StartGearPage : ScreenPage
{
    /// <summary>The id of the piece taken.</summary>
    public event Action<string>? Taken;
    public event Action? Closed;

    private readonly List<ActionButton> _takes = new();

    public StartGearPage(RogueRun run, IReadOnlyList<string> pieces, ContentPack pack)
    {
        Pieces = pieces;
        if (NewLook.On)
        {
            var made = PaperView.Fill(this, Body, PageGrounds.OfRun(RunBankText.GearName), p => RunGifts.StartGear(p, new Traveller(run, pack, null), pieces.Select(pack.GearById).ToArray(),
                piece => RunGear.WornFor(run, pack, piece), i => Taken?.Invoke(pieces[i])));
            for (int i = 0; i < pieces.Count; i++) _takes.Add(made.Buttons[$"StartGear_{i}"]);
            return;
        }
        var tiles = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string id in pieces)
        {
            var piece = pack.GearById(id);
            var take = PageParts.Button("Take", () => Taken?.Invoke(id));
            take.FontSize = 17;
            take.Padding = new Thickness(20, 4, 20, 5);
            _takes.Add(take);
            var tile = RunParts.GearTile(piece, pack, take, lines: 9, width: 240, text: 1.2);
            RunParts.GearTip(tile, piece, pack, RunGear.WornFor(run, pack, piece));
            tiles.Children.Add(tile);
        }
        Background = LookPage.Of(PageGrounds.OfRun(RunBankText.GearName));
        RunParts.Rows(Body, RunParts.Head(RunBankText.GearName, null),
            RunParts.Standard(run, pack, EventKind.Treasure, RunBankText.GearName, "Take one piece. Your wizard puts it on at once.", tiles));
    }

    protected override void Leave() => Closed?.Invoke();

    /// <summary>The pieces on offer (ids), in order, and their Take boards.</summary>
    internal IReadOnlyList<string> Pieces { get; }
    internal IReadOnlyList<ActionButton> Takes => _takes;
}
