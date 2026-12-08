using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>
/// Our own vector glyph for each <see cref="IconKind"/>, as a WPF path mini-language string in a 0..100 box, even-odd
/// fill ("F0"). The attack/heal/blade/weakness/shield/trap/removal/stun/reshuffle glyphs match docs/cards-preview.html;
/// aura, the over-time pair and the stun block are our own, drawn to read apart at a glance. Pure: no WPF types.
/// </summary>
public static class IconGeometry
{
    private static readonly Dictionary<IconKind, string> Paths = new()
    {
        [IconKind.Damage] = "M50 8 59 36 88 28 67 50 90 70 60 64 50 92 40 64 10 70 33 50 12 28 41 36Z",
        [IconKind.Heal] = "M50 88C18 62 10 46 14 31 19 13 41 13 50 31 59 13 81 13 86 31 90 46 82 62 50 88Z",
        [IconKind.Blade] = "M78 8 92 22 47 67 33 53ZM26 51 49 74 42 81 34 73 18 89 11 82 27 66 19 58Z",
        [IconKind.Weakness] = "M22 12 36 8 58 30 46 42ZM64 37 78 51 56 73 50 50ZM49 70 32 53 25 60 33 68 13 86 20 92 38 75 43 78Z",
        [IconKind.Shield] = "M50 8 86 20V48C86 70 70 84 50 93 30 84 14 70 14 48V20Z",
        [IconKind.Trap] = "M8 66 20 30 30 56 40 20 50 56 60 20 70 56 80 30 92 66ZM8 72H92V84H8Z",
        [IconKind.Dispel] = "M22 10 50 38 78 10 90 22 62 50 90 78 78 90 50 62 22 90 10 78 38 50 10 22Z",
        [IconKind.Stun] = "M58 6 18 56H44L36 94 82 40H54Z",
        [IconKind.Reshuffle] = "M50 14A36 36 0 0 1 84 38L94 34 82 60 62 46 72 42A24 24 0 0 0 28 40L16 36A36 36 0 0 1 50 14ZM50 86A36 36 0 0 1 16 62L6 66 18 40 38 54 28 58A24 24 0 0 0 72 60L84 64A36 36 0 0 1 50 86Z",
        // Our own glyphs below.
        [IconKind.Aura] = "M50 10A40 40 0 1 0 50.1 10ZM50 28A22 22 0 1 1 49.9 28Z",
        [IconKind.DamageOverTime] = "M50 6C64 30 80 42 80 62A30 30 0 1 1 20 62C20 42 36 30 50 6ZM50 40 42 62H50L47 84 64 58H53Z",
        [IconKind.HealOverTime] = "M50 10A40 40 0 1 0 50.1 10ZM44 30H56V44H70V56H56V70H44V56H30V44H44Z",
        [IconKind.Charm] = "M50 6 60 40 94 50 60 60 50 94 40 60 6 50 40 40Z",
        [IconKind.Global] = "M50 8A42 42 0 1 0 50.1 8ZM50 18C60 26 66 38 66 46H34C34 38 40 26 50 18ZM34 54H66C66 62 60 74 50 82 40 74 34 62 34 54ZM35 22C29 30 26 38 25 46H18C20 35 26 27 35 22ZM65 22C74 27 80 35 82 46H75C74 38 71 30 65 22ZM18 54H25C26 62 29 70 35 78 26 73 20 65 18 54ZM75 54H82C80 65 74 73 65 78 71 70 74 62 75 54Z",
        // A prism: a triangle with a smaller one cut out, and a ray in and out. An absorb: a shield with a hole that swallows. A dispel:
        // a ring with a bar across. Pips: three round coins.
        [IconKind.Prism] = "M50 12 88 82H12ZM50 34 31 70H69ZM2 56 22 48 19 56 4 63ZM78 48 98 56 96 63 81 56Z",
        [IconKind.Absorb] = "M50 8 86 20V48C86 70 70 84 50 93 30 84 14 70 14 48V20ZM50 30A18 18 0 1 0 50.1 30ZM50 40A8 8 0 1 1 49.9 40Z",
        [IconKind.Counter] = "M50 8A42 42 0 1 0 50.1 8ZM50 20A30 30 0 0 1 68 26L26 68A30 30 0 0 1 50 20ZM74 32A30 30 0 0 1 32 74Z",
        [IconKind.Pips] = "M50 10A19 19 0 1 0 50.1 10ZM27 50A19 19 0 1 0 27.1 50ZM73 50A19 19 0 1 0 73.1 50Z",
        // A card with a plus on it. A closed eye. An hourglass.
        [IconKind.Enchant] = "M22 8H78V92H22ZM45 30V45H30V55H45V70H55V55H70V45H55V30Z",
        [IconKind.Hidden] = "M6 40 16 34C26 50 38 56 50 56 62 56 74 50 84 34L94 40C91 46 87 51 82 55L90 66 81 72 73 62C69 64 65 66 61 67L64 80 53 82 51 68H49L47 82 36 80 39 67C35 66 31 64 27 62L19 72 10 66 18 55C13 51 9 46 6 40Z",
        [IconKind.Waiting] = "M20 8H80V18H74C74 34 66 42 56 50 66 58 74 66 74 82H80V92H20V82H26C26 66 34 58 44 50 34 42 26 34 26 18H20ZM36 18C37 28 42 34 50 40 58 34 63 28 64 18ZM50 60C42 66 37 72 36 82H64C63 72 58 66 50 60Z",
        // A little one with two ears. A nail, point up.
        [IconKind.Minion] = "M22 6 40 24C46 22 54 22 60 24L78 6 80 40C86 62 74 80 64 84V94H53V87H47V94H36V84C26 80 14 62 20 40ZM36 44A7 7 0 1 0 36.1 44ZM64 44A7 7 0 1 0 64.1 44ZM38 66C44 74 56 74 62 66L58 62C54 66 46 66 42 62Z",
        [IconKind.Spike] = "M50 4 60 34V74H82V88H18V74H40V34Z",
        // A ghost with two eyes. A horn. A dove's olive branch, as three leaves. A spiral. A ring over a heart. Two arrows round a star.
        [IconKind.Shadow] = "M50 6C76 6 84 28 82 50L90 94 74 82 62 95 50 82 38 95 26 82 10 94 18 50C16 28 24 6 50 6ZM38 34A7 9 0 1 0 38.1 34ZM62 34A7 9 0 1 0 62.1 34Z",
        [IconKind.Taunt] = "M8 38H30L72 14V86L30 62H26L34 88H20L14 62H8ZM78 34C90 40 90 60 78 66ZM82 18 94 8 98 14 87 24ZM82 82 94 92 98 86 87 76Z",
        [IconKind.Pacify] = "M14 88 46 50 52 56 22 94ZM44 48C30 30 40 12 58 6 66 24 62 40 44 48ZM54 54C62 34 80 28 96 34 90 52 74 62 54 54ZM44 62C58 62 72 72 72 90 54 90 44 78 44 62Z",
        [IconKind.Beguile] = "M50 10A40 40 0 1 0 90 50H78A28 28 0 1 1 50 22ZM50 32A18 18 0 1 0 68 50H56A6 6 0 1 1 50 44ZM62 8 70 24 92 10 78 32 94 38 64 40Z",
        [IconKind.Guardian] = "M50 4C72 4 84 8 84 15 84 22 72 26 50 26 28 26 16 22 16 15 16 8 28 4 50 4ZM50 10C36 10 28 12 28 15 28 18 36 20 50 20 64 20 72 18 72 15 72 12 64 10 50 10ZM50 94C22 72 16 60 19 48 23 34 41 34 50 48 59 34 77 34 81 48 84 60 78 72 50 94Z",
        [IconKind.Polymorph] = "M50 6A44 44 0 0 1 92 38L80 40A32 32 0 0 0 30 24L38 34 8 38 12 8 21 16A44 44 0 0 1 50 6ZM50 94A44 44 0 0 1 8 62L20 60A32 32 0 0 0 70 76L62 66 92 62 88 92 79 84A44 44 0 0 1 50 94ZM50 32 55 45 68 45 58 53 62 66 50 58 38 66 42 53 32 45 45 45Z",
        [IconKind.StunBlock] = "M50 8 84 19V46C84 68 69 82 50 91 31 82 16 68 16 46V19ZM54 28 38 54H50L46 76 66 48H52Z",
    };

    /// <summary>The glyph path for a kind, prefixed with "F0 " (even-odd fill) for the WPF path parser.</summary>
    public static string Path(IconKind kind) =>
        "F0 " + (Paths.TryGetValue(kind, out var p) ? p : Paths[IconKind.Aura]);

    /// <summary>True when every kind has a glyph (a guard for the unit test).</summary>
    public static bool Covers(IconKind kind) => Paths.ContainsKey(kind);
}
