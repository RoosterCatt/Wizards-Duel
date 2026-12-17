using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A small wizard head: a box that clips the figure drawn in it to the box (the toolkit's <see cref="Border"/> draws its child over its edge).</summary>
internal sealed class HeadCrop : Border
{
    public override Rect? ClipToBounds => RenderBounds;
}

/// <summary>One voter of a room (P1): their head and name on a small plate. The twin of the WPF <c>Vote_&lt;id&gt;</c> plate.</summary>
internal sealed class VoteMarker : Border
{
    public VoteMarker(RogueMember voter, bool mine) => (Voter, Mine) = (voter, mine);

    /// <summary>The party member who voted.</summary>
    public RogueMember Voter { get; }

    /// <summary>True for the local player's own vote (drawn with the thicker, cream outline).</summary>
    public bool Mine { get; }
}

/// <summary>One room of the vote list (P1): the room and the markers of the people who voted for it.</summary>
internal sealed class VoteRoom : Border
{
    public VoteRoom(int nodeId) => NodeId = nodeId;

    /// <summary>The node id of the room.</summary>
    public int NodeId { get; }
}

internal static partial class RogueScreens
{
    // ---- [P1] who voted for which room (co-op) ----

    /// <summary>How tall one vote marker is with the gap under it: the map stacks the voters of one room by this.</summary>
    internal const double VoteSlot = 34;

    /// <summary>A small wizard head, <paramref name="width"/> wide: the hat and face of the <see cref="WizardFigure"/> of the school, in the school's colour, cut from the figure's 100 x 160 frame
    /// (brim to brim, hat tip to beard: 64 x 84 of it).</summary>
    internal static Element Portrait(string school, double width)
    {
        double k = width / 64;
        string colour = Palette.SchoolColour(school);
        var figure = new WizardFigure { Width = 100 * k, Height = 160 * k };
        figure.Set(school, colour, Facing.Away, Pose.Stand);
        Canvas.SetLeft(figure, -18 * k);
        Canvas.SetTop(figure, -4 * k);
        var crop = new Canvas { Width = width, Height = 84 * k };
        crop.Children.Add(figure);
        return new HeadCrop
        {
            Child = crop, Background = GlTheme.Blend(colour, "#0e2426", 0.5), BorderBrush = GlTheme.Brush(colour), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    /// <summary>One voter of a room: their head and their name on a small plate. Mine is outlined in cream.</summary>
    internal static VoteMarker VoteMarkerFor(RogueMember who, bool mine)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Portrait(who.School, 17));
        var name = Line(who.Name, 12, mine ? Sketch.Letters : Palette.Paper, true);
        (name.Margin, name.MaxWidth, name.VerticalAlignment) = (new Thickness(4, 0, 3, 0), 72, VerticalAlignment.Center);
        row.Children.Add(name);
        return new VoteMarker(who, mine)
        {
            Child = row, Height = VoteSlot - 2, Margin = new Thickness(2, 0, 2, 2), Padding = new Thickness(1), CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left,
            BorderThickness = new Thickness(mine ? 2.5 : 1), BorderBrush = GlTheme.Brush(mine ? Sketch.Edge : "#3a6e6f"), Background = GlTheme.Brush("#173a3b"),
        };
    }

    /// <summary>The voters of the view, room by room (the room's node id to the party members who voted for it, in lobby order). A vote of somebody the party does not list is left out.</summary>
    internal static IEnumerable<(int Node, IReadOnlyList<RogueMember> Voters)> VotersByRoom(RogueView view) =>
        view.Votes.GroupBy(v => v.Value).OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<RogueMember>)g.OrderBy(v => v.Key).Select(v => view.Party.FirstOrDefault(m => m.Id == v.Key)).OfType<RogueMember>().ToList()))
            .Where(r => r.Item2.Count > 0);

    /// <summary>"The votes" for the page that waits once my vote is in: each room somebody voted for, with who voted for it. Null when nobody has voted.</summary>
    internal static Element? VoteBoard(RogueView view, int myId, double width = 520)
    {
        var rooms = VotersByRoom(view).Where(r => view.Me.Map.Nodes.Any(n => n.Id == r.Node)).ToList();
        if (rooms.Count == 0) return null;
        var stack = new StackPanel { Width = width, Margin = new Thickness(0, 0, 0, 12) };       // as wide as the party under it
        stack.Children.Add(PageParts.Text("The votes", 17, Sketch.Letters, 4, bold: true));
        foreach (var (nodeId, voters) in rooms)
        {
            var node = view.Me.Map.Nodes.First(n => n.Id == nodeId);
            var line = new DockPanel();
            var picture = RunParts.Picture(node.Kind, view.Me.School, 34);
            (picture.Margin, picture.VerticalAlignment) = (new Thickness(0, 0, 10, 0), VerticalAlignment.Center);
            DockPanel.SetDock(picture, Dock.Left);
            line.Children.Add(picture);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(PageParts.Text($"{RunParts.KindName(node.Kind)}, level {node.Level}", 15, Palette.Paper, 3, bold: true));
            var heads = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var who in voters)
            {
                var marker = VoteMarkerFor(who, who.Id == myId);
                marker.Margin = new Thickness(0, 0, 6, 2);
                heads.Children.Add(marker);
            }
            words.Children.Add(heads);
            line.Children.Add(words);
            var mine = voters.Any(v => v.Id == myId);
            stack.Children.Add(new VoteRoom(nodeId)
            {
                Child = line, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5),
                BorderBrush = GlTheme.Brush(mine ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
            });
        }
        return stack;
    }
}
