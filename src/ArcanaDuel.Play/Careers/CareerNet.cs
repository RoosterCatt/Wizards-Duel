using System.Diagnostics;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a wizard wears under the name in a fight with friends (<see cref="Badges"/>). Only for the eye.</summary>
public sealed record CareerDress(string? Badge = null, string? Look = null)
{
    public static CareerDress Of(Player? player, string school) => player is null ? new CareerDress() : new CareerDress(Badges.Worn(player)?.Name, Badges.WornLook(player, school)?.Id);
}

/// <summary>What the host's and the guest's side of a career world share.</summary>
internal static class CareerNet
{
    /// <summary>How often somebody who walks says where they are.</summary>
    public static readonly TimeSpan WalkEvery = TimeSpan.FromMilliseconds(100);
    /// <summary>Friends this near to whoever touches an enemy fight along: about what one screen shows.</summary>
    public const double CloseBy = 1200;

    public static IReadOnlyList<string> Wearing(Run wizard) => wizard.GearWorn;
}

/// <summary>Friends as they are shown: their places come about ten times a second, and they walk smoothly between.</summary>
internal sealed class FriendSteps
{
    private readonly Dictionary<int, (string At, int? Branch, double X, double Depth)> _shown = new();
    private long _last = Stopwatch.GetTimestamp();

    public IReadOnlyList<CareerFriend> Show(IReadOnlyList<CareerFriend> friends)
    {
        double seconds = Math.Min(.25, Stopwatch.GetElapsedTime(_last).TotalSeconds);
        _last = Stopwatch.GetTimestamp();
        double share = 1 - Math.Exp(-seconds * 9);
        foreach (int gone in _shown.Keys.Where(id => friends.All(f => f.Id != id)).ToArray()) _shown.Remove(gone);
        var now = new CareerFriend[friends.Count];
        for (int i = 0; i < now.Length; i++)
        {
            var f = friends[i];
            var to = (f.At, f.Branch, f.X, f.Depth);
            if (_shown.TryGetValue(f.Id, out var was) && was.At == f.At && was.Branch == f.Branch && Math.Abs(was.X - f.X) < 700)
            {
                to.X = Math.Abs(f.X - was.X) < 1 ? f.X : was.X + (f.X - was.X) * share;
                to.Depth = Math.Abs(f.Depth - was.Depth) < .01 ? f.Depth : was.Depth + (f.Depth - was.Depth) * share;
            }
            _shown[f.Id] = to;
            now[i] = f with { X = to.X, Depth = to.Depth, Walks = f.Walks || Math.Abs(to.X - f.X) > 4 };
        }
        return now;
    }
}
