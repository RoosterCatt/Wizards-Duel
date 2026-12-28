using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>What there is to see on a screen, in either look. <c>WIZARDSDUEL_NEW_LOOK=1</c> runs the tests in the new one.</summary>
internal static class Seen
{
    /// <summary>In the new look a test sees the finished pictures: nobody waits here for a painter beside the screen.</summary>
    [ModuleInitializer]
    internal static void Finished() => NewLook.Wait = Started;

    private static readonly bool Started = NewLook.On;
    /// <summary>Back to the look the tests run in, after a test that chose one.</summary>
    public static void AsStarted() => (NewLook.On, NewLook.Wait) = (Started, Started);

    /// <summary>For a test about the parts or the paint of the old look: it has that look until this is disposed of.</summary>
    public static IDisposable OldLook() => Look(false, false);
    /// <summary>For a test about the new look, with its pictures finished.</summary>
    public static IDisposable NewOne() => Look(true, true);

    private static IDisposable Look(bool on, bool wait)
    {
        var had = (NewLook.On, NewLook.Wait);
        (NewLook.On, NewLook.Wait) = (on, wait);
        return new Back(() => (NewLook.On, NewLook.Wait) = had);
    }

    private sealed class Back(Action back) : IDisposable { public void Dispose() => back(); }

    /// <summary>Every part below (and including) a root, depth first.</summary>
    public static IEnumerable<Element> Parts(Element root) => root.VisualChildren.SelectMany(Parts).Prepend(root);

    /// <summary>The tests run in the new look now.</summary>
    public static bool New => NewLook.On;

    /// <summary>All words to read: the text parts, and what a page of the new look has drawn on its paper (its boards too). Of a place of such a page: the words drawn in it.</summary>
    public static IEnumerable<string> Words(Element root) => Parts(root).SelectMany(e => e switch
    {
        TextBlock t => new[] { t.Text },
        PaperView.Back paper => paper.Words,
        PaperSpot { Parent: Canvas { Children: [PaperView.Back paper, ..] } } spot when ReferenceEquals(spot, root) => paper.WordsIn(spot),       // on a page its words are said already
        _ => (IEnumerable<string>)Array.Empty<string>(),
    });

    /// <summary>The pages of the new look on a screen; the parts of a list are those of the page around it.</summary>
    private static IEnumerable<PaperView> Papers(Element root) => Parts(root).OfType<PaperView.Back>().Where(b => !b.IsList).Select(b => b.Page);

    /// <summary>The board, place or card with this id on a page of the new look; null when there is none.</summary>
    public static Element? Part(Element root, string id) => Papers(root).Select(p => p.Buttons.TryGetValue(id, out var b) ? b : p.Spots.GetValueOrDefault(id)).FirstOrDefault(e => e is not null);

    /// <summary>The same, when it has to be there.</summary>
    public static Element The(Element root, string id) => Part(root, id) ?? throw new InvalidOperationException($"no {id} on the page, only {string.Join(", ", Ids(root))}");

    /// <summary>The ids of a page of the new look that begin so, in their order: boards first.</summary>
    public static string[] Ids(Element root, string begin = "") => Papers(root).SelectMany(p => p.Buttons.Keys.Concat(p.Spots.Keys)).Where(id => id.StartsWith(begin, StringComparison.Ordinal)).ToArray();

    /// <summary>The middle of a part as it is seen, through every scale around it.</summary>
    public static Point Middle(Element part)
    {
        var r = HoverTip.OnScreen(part);
        return new(r.X + r.Width / 2, r.Y + r.Height / 2);
    }

    /// <summary>Scrolls the list a part stands in until the part is in the middle of it; a part outside a list is left alone. Draw the page again afterwards.</summary>
    public static void Reach(Element part)
    {
        for (var e = part.Parent; e is not null; e = e.Parent)
            if (e is ScrollViewer list)
            {
                Rect at = HoverTip.OnScreen(part), view = HoverTip.OnScreen(list);
                double k = view.Height / list.RenderBounds.Height;
                list.ScrollToVerticalOffset(Math.Max(0, list.VerticalOffset + (at.Y + at.Height / 2 - view.Y - view.Height / 2) / k));
                return;
            }
    }

    /// <summary>What a part says, in either look: a board its letters, a place of a page the words drawn in it, anything else the words below it.</summary>
    public static string Said(Element? part) => part switch
    {
        null => "",
        ActionButton board => board.Text,
        PickButton pick => pick.Text,
        _ => string.Join("\n", Words(part)),
    };

    /// <summary>What holds the tip of a line with a board on it: the place with this id on a page of the new look, else the line around the board.</summary>
    public static Element Line(Element root, string id, Element? board) => NewLook.On ? The(root, id) : board!.Parent!;

    /// <summary>What must hold for a page of the new look: every board, card and place is inside the window, no board or card lies on another one, and no words of the page begin under one.
    /// What stands in a list is left out: the list itself may scroll.</summary>
    public static void EverythingHasItsRoom(Element root, double w, double h, string what)
    {
        var window = new Rect(-.5, -.5, w + 1, h + 1);
        bool Holds(Rect r) => r.Left >= window.Left && r.Top >= window.Top && r.Right <= window.Right && r.Bottom <= window.Bottom;
        foreach (var paper in Parts(root).OfType<PaperView.Back>().Where(p => !p.IsList).ToArray())
        {
            static bool InList(Element? e) { for (; e is not null; e = e.Parent) if (e is ScrollViewer) return true; return false; }
            var boards = paper.Page.Buttons.Where(b => !InList(b.Value)).Select(b => (Name: b.Key, Box: HoverTip.OnScreen(b.Value)))
                .Concat(Parts(paper.Parent!).OfType<CardControl>().Where(c => !InList(c)).Select(c => (Name: "card " + c.Title, Box: HoverTip.OnScreen(c)))).ToArray();
            foreach (var (name, box) in boards.Concat(paper.Page.Spots.Where(s => !InList(s.Value)).Select(s => (s.Key, HoverTip.OnScreen(s.Value))))) Assert.True(Holds(box), $"{what}, {w}x{h}: {name} {box} is not inside the window");
            var all = HoverTip.OnScreen(paper.Parent!);
            double k = all.Width / Paper.W;
            for (int i = 0; i < boards.Length; i++)
            {
                var a = boards[i].Box;
                foreach (var b in boards.Skip(i + 1))
                    Assert.False(a.Left < b.Box.Right - .5 && b.Box.Left < a.Right - .5 && a.Top < b.Box.Bottom - .5 && b.Box.Top < a.Bottom - .5, $"{what}, {w}x{h}: {boards[i].Name} {a} and {b.Name} {b.Box} are on top of each other");
                var under = paper.Page.SaidIn((a.X - all.X) / k, (a.Y - all.Y) / k, a.Width / k, a.Height / k);
                Assert.True(under.Count == 0, $"{what}, {w}x{h}: {boards[i].Name} covers '{string.Join("', '", under)}'");
            }
        }
    }

    /// <summary>What is wrong with these names on a page of the new look: each has to be said there, whole, and to begin inside its paper (or inside the list it stands in, which may scroll).</summary>
    public static IEnumerable<string> NameProblems(Element root, IEnumerable<string> names)
    {
        var said = new List<(string Text, bool Inside)>();
        foreach (var paper in Parts(root).OfType<PaperView.Back>())
        {
            var (all, inside) = (paper.Page.SaidIn(-1e6, -1e6, 2e6, 2e6), paper.Page.SaidIn(0, 0, ((Canvas)paper.Parent!).Width, ((Canvas)paper.Parent!).Height).ToList());
            foreach (string text in all) said.Add((text, inside.Remove(text)));
        }
        foreach (string name in names)
        {
            var whole = said.Where(s => System.Text.RegularExpressions.Regex.IsMatch(s.Text, $@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(name)}(?!\w)")).ToArray();
            if (whole.Length == 0) yield return $"'{name}' is not on the page";
            else if (whole.Any(s => !s.Inside)) yield return $"'{name}' lies outside its paper";
        }
    }

    /// <summary>The pieces of gear drawn in a place of a page of the new look, by their ids.</summary>
    public static IReadOnlyList<string> Pieces(Element place) => place is PaperSpot { Parent: Canvas { Children: [PaperView.Back paper, ..] } } ? paper.PiecesIn(place) : [];

    /// <summary>All pieces of gear drawn on the pages of a screen in the new look, lists too.</summary>
    public static IReadOnlyList<string> AllPieces(Element root) => Parts(root).OfType<PaperView.Back>().SelectMany(p => p.Page.PiecesIn(-1e6, -1e6, 2e6, 2e6)).ToArray();

    /// <summary>What a drawing looks like: in the new look it is made anew each time, so two of the same are told by their paint.</summary>
    public static string Painted(CardDrawing drawing)
    {
        var picture = new CardPicture { Width = 120, Height = 90 };
        picture.Set(drawing);
        var root = new Canvas { Width = 120, Height = 90 };
        root.Children.Add(picture);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(FigureSheet.Render(root, 120, 90)));
    }

    /// <summary>The drawings on the pages of a screen in the new look, lists too, with what a wizard wears in them.</summary>
    public static IReadOnlyList<(string Name, Placed How)> Drawn(Element root)
    {
        var kept = new Kept();
        foreach (var paper in Parts(root).OfType<PaperView.Back>()) paper.Page.Paint(kept);
        return kept.Pieces;
    }

    /// <summary>The line of a page of the new look with this id is the one that stands out: it lies on yellow, as the own one of a list does.</summary>
    public static bool StandsOut(Element root, string id) => Fills(root, id).Any(f => f.StartsWith(ArtColours.Mix(Paper.Yellow, "#fffff4", .6), StringComparison.Ordinal));

    /// <summary>The colours of the sheet this place of a page of the new look lies on.</summary>
    public static string Fill(Element root, string id) => string.Join(" ", Fills(root, id));

    private static IEnumerable<string> Fills(Element root, string id)
    {
        var kept = new Kept();
        var spot = The(root, id);
        foreach (var paper in Parts(root).OfType<PaperView.Back>().Where(p => ReferenceEquals(p.Parent, spot.Parent))) paper.Page.Paint(kept);
        return kept.Sheets.Where(s => Math.Abs(s.X - Canvas.GetLeft(spot)) < .5 && Math.Abs(s.Y - Canvas.GetTop(spot)) < .5).Select(s => s.Fill).ToArray();
    }

    /// <summary>The colour these words are written in on a page of the new look, lists too; null when they are not there.</summary>
    public static string? Ink(Element root, string words)
    {
        var kept = new Kept();
        foreach (var paper in Parts(root).OfType<PaperView.Back>()) paper.Page.Paint(kept);
        return kept.Written.Where(w => w.Text == words).Select(w => w.Colour).FirstOrDefault();
    }

    /// <summary>Draws nothing and remembers which drawings were asked for.</summary>
    private sealed class Kept : IBoard
    {
        public List<(string, Placed)> Pieces { get; } = new();
        public List<(double X, double Y, string Fill)> Sheets { get; } = new();
        private readonly Stack<(double X, double Y)> _at = new();
        private (double X, double Y) At => _at.Count > 0 ? _at.Peek() : (0, 0);
        public bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default) { Pieces.Add((name, how)); return true; }
        public List<(string Text, string Colour)> Written { get; } = new();
        public double Wide(string text, double size) => text.Length * size;
        public void Words(string text, double x, double y, double size, in Inked ink, double align = 0.5) { }
        public void Shape(string path, string? fill, string? line = null, double width = 0) { if (fill is not null) Sheets.Add((At.X, At.Y, fill)); }
        public void Glow(double x, double y, double rx, double ry, string colour, double strength) { }
        public double TextWide(string text, double size, bool bold = true) => text.Length * size;
        public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true) => Written.Add((text, colour));
        public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1) => _at.Push((At.X + x, At.Y + y));
        public void Pop() => _at.Pop();
    }

    /// <summary>The one of a row that is chosen, in either look.</summary>
    public static bool On(this Element part) => part switch
    {
        PaperButton board => board.On,
        PickButton pick => pick.On,
        SchoolTile tile => tile.On,
        RulesPage.BackpackTab tab => tab.On,
        PaperSpot { On: { } on } => on,
        ActionButton board => board.Picked,
        _ => throw new InvalidOperationException($"{part.GetType().Name} is nothing to choose"),
    };

    /// <summary>A click on it does something. A place of a page with nothing to do is only there to be read.</summary>
    public static bool Works(this Element part) => part switch { ActionButton b => b.IsEnabled, PaperSpot s => s.Works, _ => true };

    /// <summary>Does what a click on it does, without the mouse.</summary>
    public static void Tap(this Element part)
    {
        switch (part)
        {
            case Tappable t: t.Tap(); break;
            case PaperSpot s: s.Tap(); break;
            default: part.OnKeyDown(new KeyEventArgs(ArcanaDuel.Render.Windowing.Key.Enter)); break;
        }
    }

    /// <summary>The board of a mode on the modes page.</summary>
    public static Element Mode(ScreenPage page, string id) => ((ModesPage)page).ModeButtons.Single(b => b.Mode.Id == id).Pick;

    /// <summary>What this board of the old look or its twin in the new one is, by the id of the page.</summary>
    public static Element Or(Element root, string id, Func<Element> old) => NewLook.On ? The(root, id) : old();
}
