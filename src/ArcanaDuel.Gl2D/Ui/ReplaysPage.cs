using System;
using System.Globalization;
using System.IO;
using ArcanaDuel.App.Logic;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The saved duels (user, 2026-12-05), newest first: watch one again or delete it. The Gl2D twin of the WPF <c>ReplaysPage</c>. Deleting asks first on the parchment of <see cref="Sketch.Ask"/>
/// (the toolkit has no blocking box, so the answer comes to a callback). A replay that cannot be read is listed with the reason and can only be deleted. A title too long for its line is cut with dots
/// (<see cref="OneLine"/>: the toolkit's text has no trimming).
/// </summary>
public sealed class ReplaysPage : ScreenPage
{
    private readonly ContentPack pack;
    private readonly ReplayBook book;
    private readonly StackPanel rows = new();
    private readonly PaperHost? paper;          // [new look] the page
    private ActionButton? back;
    private double at;

    /// <summary>Back to where the player came from.</summary>
    public event Action? Closed;

    /// <summary>The player wants to watch this replay (the router plays it).</summary>
    public event Action<Replay>? WatchWanted;

    public ReplaysPage(ContentPack pack, ReplayBook book)
    {
        (this.pack, this.book) = (pack, book);
        if (NewLook.On)
        {
            Background = LookPage.Of(new PageGround(null));
            Body.Children.Add(paper = new PaperHost());
            Fill();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        back = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        head.Children.Add(PageParts.Heading("Replays", 28));
        Body.Children.Add(head);

        var scroll = PageParts.Scroll(rows, VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
        Fill();
    }

    /// <summary>The Back board.</summary>
    public ActionButton BackButton => paper?.Buttons["Back"] ?? back!;

    /// <summary>How many replays are listed.</summary>
    internal int Count { get; private set; }

    /// <summary>The Watch boards, in the order of the list (none for a replay that can not be read).</summary>
    internal System.Collections.Generic.IReadOnlyList<ActionButton?> WatchButtons => watch;

    /// <summary>The Delete boards, in the order of the list.</summary>
    internal System.Collections.Generic.IReadOnlyList<ActionButton> DeleteButtons => delete;

    private readonly System.Collections.Generic.List<ActionButton?> watch = new();
    private readonly System.Collections.Generic.List<ActionButton> delete = new();

    protected override void Leave() => Closed?.Invoke();

    private void Fill()
    {
        rows.Children.Clear();
        watch.Clear();
        delete.Clear();
        var all = book.All(pack);
        Count = all.Count;
        if (paper is not null)
        {
            var saved = all.Select(one => EndPages.Of(one.Replay, Path.GetFileNameWithoutExtension(one.Path), About(one.Replay, one.WhyNot), r => WatchWanted?.Invoke(r),
                () => Delete(one.Path, one.Replay?.Title ?? Path.GetFileNameWithoutExtension(one.Path)))).ToArray();
            paper.Show(p => EndPages.Replays(p, saved, () => Closed?.Invoke(), at, to => at = to));
            for (int i = 0; i < saved.Length; i++)
            {
                watch.Add(paper.Buttons.GetValueOrDefault($"WatchReplay{i}"));
                delete.Add(paper.Buttons[$"DeleteReplay{i}"]);
            }
            return;
        }
        var (panel, body) = PageParts.Panel(all.Count == 0 ? "No replays yet" : $"{all.Count} saved", 820);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Margin = new Thickness(0, 6, 0, 16);
        if (all.Count == 0)
            body.Children.Add(PageParts.Text("At the end of a duel, Save replay keeps it here. A duel you watched in a lobby can be saved from the lobby's news.", 17, Palette.Paper));
        for (int i = 0; i < all.Count; i++)
        {
            var (path, replay, why) = all[i];
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string title = replay?.Title ?? Path.GetFileNameWithoutExtension(path);
            ActionButton? watchButton = null;
            if (replay is not null)
            {
                watchButton = PageParts.Button("Watch", () => WatchWanted?.Invoke(replay), primary: true);
                watchButton.Margin = new Thickness(12, 0, 0, 0);
                buttons.Children.Add(watchButton);
            }
            watch.Add(watchButton);
            var deleteButton = PageParts.Button("Delete", () => Delete(path, title));
            deleteButton.Margin = new Thickness(8, 0, 0, 0);
            delete.Add(deleteButton);
            buttons.Children.Add(deleteButton);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);

            var words = new StackPanel();
            words.Children.Add(new OneLine(title, 18 * PageParts.TextScale, bold: true, GlTheme.Brush(Palette.Paper)));
            string about = About(replay, why);
            words.Children.Add(PageParts.Text(about, 14));
            row.Children.Add(words);
            body.Children.Add(row);
        }
        rows.Children.Add(panel);
        OwnerHost?.InvalidateLayout();
    }

    private static string About(Replay? replay, string? why) => replay is null ? why ?? ""
        : $"{replay.Saved.ToLocalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)}. {Format(replay)}"
          + (replay.SameGame ? "" : $" Saved by version {replay.Version}: it may go differently in this one.");

    private static string Format(Replay r) =>
        $"{r.WholePlan.SideA.Count} against {r.WholePlan.SideB.Count}, {(r.Plan.Format == ArcanaDuel.Core.DuelFormat.PvE ? "PvE" : "PvP")}, level {r.Plan.Level}.";

    private void Delete(string path, string title) =>
        Sketch.Ask(Over, "Delete replay", $"Delete the replay \"{title}\"? It can not be brought back.", "Delete", "Keep", answered: yes =>
        {
            if (!yes) return;
            try { book.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Fill();
        });

    /// <summary>One line of words that is cut with dots when it does not fit the room it is given (WPF <c>TextTrimming.CharacterEllipsis</c>).</summary>
    private sealed class OneLine : Element
    {
        private static UiFonts? shared;
        private readonly string text;
        private readonly double size;
        private readonly bool bold;
        private readonly Brush foreground;

        public OneLine(string text, double size, bool bold, Brush foreground)
        {
            (this.text, this.size, this.bold, this.foreground) = (text, size, bold, foreground);
            IsHitTestVisible = false;
        }

        private IFontProvider Fonts => OwnerHost?.Fonts ?? (shared ??= UiFonts.Lato());

        protected override Size MeasureOverride(Size available)
        {
            var atlas = Fonts.Atlas(bold, size);
            // Never asks for more than it is given: a long title takes the room there is and is cut to it when drawn.
            return new Size(Math.Min(atlas.Measure(text, kern: true).Width, double.IsInfinity(available.Width) ? double.MaxValue : available.Width), atlas.LineHeight);
        }

        public override void OnRender(DrawingContext dc)
        {
            var atlas = dc.Fonts.Atlas(bold, size);
            string shown = Cut(atlas, text, RenderBounds.Width);
            if (shown.Length > 0) dc.DrawText(shown, bold, size, TextBlock.On(Parent, foreground), new Point(RenderBounds.X, RenderBounds.Y));
        }

        /// <summary>The text as it fits the width: whole, or its start and "..." (a real ellipsis sign).</summary>
        internal static string Cut(GlyphAtlas atlas, string text, double width)
        {
            if (atlas.Measure(text, kern: true).Width <= width + 0.01) return text;
            int lo = 0, hi = text.Length;      // the longest start that fits with the dots
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (atlas.Measure(text[..mid].TrimEnd() + "…", kern: true).Width <= width) lo = mid; else hi = mid - 1;
            }
            return lo == 0 ? "" : text[..lo].TrimEnd() + "…";
        }
    }
}
