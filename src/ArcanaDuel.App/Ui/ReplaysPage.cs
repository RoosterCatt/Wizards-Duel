using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The saved duels (user, 2026-12-05), newest first: watch one again or delete it.</summary>
internal sealed class ReplaysPage : Grid
{
    private readonly ContentPack _pack;
    private readonly ReplayBook _book;
    private readonly StackPanel _rows = new();
    private readonly PaperHost? _paper;          // [new look] the page
    private double _at;

    public event Action? Closed;
    public event Action<Replay>? WatchWanted;

    public ReplaysPage(ContentPack pack, ReplayBook book)
    {
        (_pack, _book) = (pack, book);
        if (NewLook.On)
        {
            LookPage.Lay(this, new PageGround(null));
            Children.Add(_paper = new PaperHost());
            Fill();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }
        Background = Sketch.Felt;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text("Replays", 28, Palette.Paper, bold: true));
        Children.Add(head);

        var scroll = PageParts.Scroll(_rows, VerticalAlignment.Top);
        SetRow(scroll, 1);
        Children.Add(scroll);
        Fill();
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    internal int Count { get; private set; }

    private void Fill()
    {
        _rows.Children.Clear();
        var all = _book.All(_pack);
        Count = all.Count;
        if (_paper is not null)
        {
            var saved = all.Select(one => EndPages.Of(one.Replay, System.IO.Path.GetFileNameWithoutExtension(one.Path), About(one.Replay, one.WhyNot), r => WatchWanted?.Invoke(r),
                () => Delete(one.Path, one.Replay?.Title ?? System.IO.Path.GetFileNameWithoutExtension(one.Path)))).ToArray();
            _paper.Show(p => EndPages.Replays(p, saved, () => Closed?.Invoke(), _at, to => _at = to));
            return;
        }
        var (panel, body) = PageParts.Panel(all.Count == 0 ? "No replays yet" : $"{all.Count} saved", 820);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Margin = new Thickness(0, 6, 0, 16);
        if (all.Count == 0)
            body.Children.Add(PageParts.Text("At the end of a duel, Save replay keeps it here. A duel you watched in a lobby can be saved from the lobby's news.", 17, Palette.Paper)
                .With(t => t.TextWrapping = TextWrapping.Wrap));
        for (int i = 0; i < all.Count; i++)
        {
            var (path, replay, why) = all[i];
            int at = i;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (replay is not null)
            {
                var watch = PageParts.Button("Watch", $"WatchReplay{at}", () => WatchWanted?.Invoke(replay), primary: true);
                watch.Margin = new Thickness(12, 0, 0, 0);
                buttons.Children.Add(watch);
            }
            var delete = PageParts.Button("Delete", $"DeleteReplay{at}", () => Delete(path, replay?.Title ?? System.IO.Path.GetFileNameWithoutExtension(path)));
            delete.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(delete);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);

            var words = new StackPanel();
            words.Children.Add(PageParts.Text(replay?.Title ?? System.IO.Path.GetFileNameWithoutExtension(path), 18, Palette.Paper, bold: true)
                .With(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
            string about = About(replay, why);
            words.Children.Add(PageParts.Text(about, 14).With(t => t.TextWrapping = TextWrapping.Wrap));
            row.Children.Add(words);
            body.Children.Add(row);
        }
        _rows.Children.Add(panel);
    }

    private static string About(Replay? replay, string? why) => replay is null ? why ?? ""
        : $"{replay.Saved.ToLocalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)}. {Format(replay)}"
          + (replay.SameGame ? "" : $" Saved by version {replay.Version}: it may go differently in this one.");

    private static string Format(Replay r) =>
        $"{r.WholePlan.SideA.Count} against {r.WholePlan.SideB.Count}, {(r.Plan.Format == Core.DuelFormat.PvE ? "PvE" : "PvP")}, level {r.Plan.Level}.";

    private void Delete(string path, string title)
    {
        if (!Sketch.Ask(Window.GetWindow(this), "Delete replay", $"Delete the replay \"{title}\"? It can not be brought back.", "Delete", "Keep")) return;
        try { _book.Delete(path); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        Fill();
    }
}
