using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>A seat's place on the ring, as fractions of the ring box (0..1): the disc centre, a depth (0 at the far back,
/// 1 at the near front) that drives the perspective scaling, and the position mark (1..4).</summary>
public readonly record struct SeatSpot(double X, double Y, double Depth, int Mark);

/// <summary>
/// Where each wizard's disc sits around the duelling ring, following docs/reference-images/duel-circle-order.png. The
/// player's side (team 0) owns the bottom and the left of the ring: place 1 at the bottom (a little left), 2 lower-left,
/// 3 left, 4 upper-left. The opponent's side (team 1) owns the top and the right, mirrored through the centre: 1 top (a
/// little right), 2 upper-right, 3 right, 4 lower-right. The ring is drawn in perspective (the box is wide and short), so
/// a disc near the front is larger than one at the back. Pure maths: no WPF, unit-tested.
/// </summary>
public static class CircleLayout
{
    public const double CentreX = 0.5;
    public const double CentreY = 0.5;

    /// <summary>Half-width / half-height of the disc ring inside its box (the box itself is short, which squashes it).</summary>
    public const double RadiusX = 0.42;
    public const double RadiusY = 0.40;

    /// <summary>The clockwise angles (degrees, y-down: 90° = bottom, 180° = left) of the player's four places, in the
    /// reference order. The opponent's places are these plus 180°.</summary>
    private static readonly double[] YourAnglesDeg = { 100, 140, 180, 220 };

    /// <summary>The most wizards a side (8 against 8, user 2026-12-05).</summary>
    public const int MaxSide = 8;

    /// <summary>A side of more than four: the sides stand in two rows, the other side along the back of the ring and yours along the front, as
    /// in the 4 against 8 picture (`Screenshots/most accurate references yet/w101-4v8.png`). The plates go in a row above and below.</summary>
    public static bool IsWide(int sideSize) => sideSize > 4;

    /// <summary>The angle between two places of a row in a wide circle: eight fill the row, fewer stand in its middle at the same distance.</summary>
    private const double RowStepDeg = 132.0 / (MaxSide - 1);

    /// <summary>How many places of a side have to fit on the ring: up to the last one that is taken on either side, minions included.</summary>
    public static int SideSize(DuelView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Math.Clamp(view.Wizards.Select(w => w.Seat.Position + 1).DefaultIfEmpty(1).Max(), 1, MaxSide);
    }

    /// <summary>The places one side takes: up to its last one that is taken.</summary>
    public static int TeamSize(DuelView view, int team)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Math.Clamp(view.Wizards.Where(w => w.Seat.Team == team).Select(w => w.Seat.Position + 1).DefaultIfEmpty(1).Max(), 1, MaxSide);
    }

    /// <param name="teamSize">In a wide circle: the places of the seat's own side, so a side of four stands in the middle of its row.</param>
    public static SeatSpot Of(Seat seat, int sideSize, int? teamSize = null)
    {
        // A pet place (0.8.4.1 item 8a, a seat below 0): just behind its wizard, out of the ring and half a place along it, so both are seen.
        bool pet = seat.Position < 0;
        var (deg, mark, step) = AngleOf(pet ? seat with { Position = -1 - seat.Position } : seat, sideSize, teamSize);
        double reach = pet ? PetReach : 1.0;
        if (pet) deg += step / 2;
        double t = deg * Math.PI / 180.0;
        double x = CentreX + RadiusX * reach * Math.Cos(t);
        double y = CentreY + RadiusY * reach * Math.Sin(t);
        double depth = Math.Clamp((reach * Math.Sin(t) + 1.0) / 2.0, 0.0, 1.0);   // 1 at the bottom (nearest), 0 at the top (farthest)
        return new SeatSpot(x, y, depth, mark);
    }

    /// <summary>How far out of the ring a pet place is, as a part of the ring's radius.</summary>
    public const double PetReach = 1.2;

    /// <summary>The order of seats on a side: the places, each with its pet place right after it.</summary>
    public static int OrderOf(Seat seat) => seat.Position >= 0 ? 2 * seat.Position : 2 * (-1 - seat.Position) + 1;

    /// <summary>The angle of a place on the ring (degrees, y-down), its position mark, and the angle to the next place of its side.</summary>
    private static (double Deg, int Mark, double Step) AngleOf(Seat seat, int sideSize, int? teamSize)
    {
        if (IsWide(sideSize))
        {
            int count = Math.Clamp(teamSize ?? sideSize, 1, MaxSide);
            int at = Math.Clamp(seat.Position, 0, count - 1);
            double off = (count - 1) / 2.0 - at;           // the first place on the left
            return (seat.Team == 0 ? 90 + RowStepDeg * off : 270 - RowStepDeg * off, at + 1, seat.Team == 0 ? -RowStepDeg : RowStepDeg);
        }
        int n = Math.Clamp(sideSize, 1, 4);
        int pos = Math.Clamp(seat.Position, 0, n - 1);
        return (YourAnglesDeg[pos] + (seat.Team == 0 ? 0 : 180), pos + 1, YourAnglesDeg[1] - YourAnglesDeg[0]);
    }

    /// <summary>The figure's size multiplier for its depth: a disc at the front is full size, one at the back is smaller.</summary>
    public static double Scale(double depth) => 0.74 + 0.26 * Math.Clamp(depth, 0.0, 1.0);

    /// <summary>Every occupied seat for a side size, team 0 then team 1, in position order.</summary>
    /// <param name="sizeB">The other side's places when it differs (4 against 8).</param>
    public static IReadOnlyList<(Seat Seat, SeatSpot Spot)> All(int sideSize, int? sizeA = null, int? sizeB = null)
    {
        int n = Math.Clamp(sideSize, 1, MaxSide);
        var list = new List<(Seat, SeatSpot)>(n * 2);
        for (int team = 0; team <= 1; team++)
        {
            int count = Math.Clamp((team == 0 ? sizeA : sizeB) ?? n, 1, n);
            for (int pos = 0; pos < count; pos++)
            {
                var seat = new Seat(team, pos);
                list.Add((seat, Of(seat, n, count)));
            }
        }
        return list;
    }
}
