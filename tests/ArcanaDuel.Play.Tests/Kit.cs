using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Small builders so a test can say what it needs in one line. Everything here is a plain record or a Core type.</summary>
internal static class Kit
{
    public const string Minus = "−";
    public const string EnDash = "–";
    public const string Dash = "–";

    public static readonly string[] Any = Array.Empty<string>();

    // ---- effects as a screen sees them ----

    public static CombatantEffect Blade(double percent, string spell, params string[] schools) =>
        new(CombatantEffectKind.Blade, percent, schools, 0, 1) { SpellId = spell };

    public static CombatantEffect Weakness(double percentNegative, string spell, params string[] schools) =>
        new(CombatantEffectKind.Weakness, percentNegative, schools, 0, 1) { SpellId = spell };

    public static CombatantEffect Shield(double percentNegative, string spell, params string[] schools) =>
        new(CombatantEffectKind.Shield, percentNegative, schools, 0, 1) { SpellId = spell };

    public static CombatantEffect Trap(double percent, string spell, params string[] schools) =>
        new(CombatantEffectKind.Trap, percent, schools, 0, 1) { SpellId = spell };

    public static CombatantEffect Fx(CombatantEffectKind kind, double percent = 0, int amount = 0, int remaining = 1,
        double incoming = 0, params string[] schools) =>
        new(kind, percent, schools, amount, remaining) 
        {
            Modifiers = kind == CombatantEffectKind.Aura ? new AuraEffect(percent, incoming, remaining).Modifiers : Array.Empty<Modifier>(),
        };

    // ---- views ----

    public static WizardView Wiz(int team, int pos, string name, string school = "fire", int health = 1000, bool down = false,
        bool player = false, params CombatantEffect[] effects) =>
        new(new Seat(team, pos), name, school, 50, down ? 0 : health, 1000, 0, 0, effects, down, player);

    public static DuelView View(IReadOnlyList<WizardView> wizards, IReadOnlyList<CardView>? hand = null, Seat? acting = null,
        int sideCount = 3, int round = 1, int startingTeam = 0) =>
        new(round, startingTeam, DuelFormat.PvE, wizards.Select(w => w.Seat).ToArray(), acting, wizards,
            hand ?? Array.Empty<CardView>(), 14, sideCount);

    /// <summary>The player on seat 0:0 and one enemy on 1:0.</summary>
    public static DuelView OneVsOne(IReadOnlyList<CardView>? hand = null, Seat? acting = null, int sideCount = 3,
        CombatantEffect[]? mine = null, CombatantEffect[]? theirs = null) =>
        View(new[]
        {
            Wiz(0, 0, "You", "fire", player: true, effects: mine ?? Array.Empty<CombatantEffect>()),
            Wiz(1, 0, "Rival", "ice", effects: theirs ?? Array.Empty<CombatantEffect>()),
        }, hand, acting ?? new Seat(0, 0), sideCount);

    /// <summary>2 against 2: you 0:0, ally 0:1, enemies 1:0 and 1:1.</summary>
    public static DuelView TwoVsTwo(bool allyDown = false, bool enemy1Down = false, Seat? acting = null,
        IReadOnlyList<CardView>? hand = null) =>
        View(new[]
        {
            Wiz(0, 0, "You", "fire", player: true),
            Wiz(0, 1, "Friend", "storm", down: allyDown),
            Wiz(1, 0, "Rival", "ice"),
            Wiz(1, 1, "Rival Two", "death", down: enemy1Down),
        }, hand, acting ?? new Seat(0, 0));

    /// <summary>A snapshot of a real Core duel: team A is team 0 (its first wizard is the player), team B is team 1.</summary>
    public static DuelView ViewOf(DuelState duel)
    {
        WizardView Of(Combatant c, int team, int pos) => new(new Seat(team, pos), c.Name, c.SchoolId, 50, c.Health, c.MaxHealth,
            c.Pips.PlainPips, c.Pips.PowerPips, c.Effects, c.IsDefeated, team == 0 && pos == 0);
        var wizards = duel.TeamA.Select((c, i) => Of(c, 0, i)).Concat(duel.TeamB.Select((c, i) => Of(c, 1, i))).ToArray();
        return View(wizards, acting: new Seat(0, 0));
    }

    public static CardView Card(int id, Spell spell, bool treasure = false, bool canPay = true) => new(id, spell, treasure, canPay);

    // ---- spells ----

    public static Spell Attack(string id, string name, string school, int cost, int min, int max, double accuracy = 0.8,
        TargetMode mode = TargetMode.SingleEnemy) =>
        new(id, name, school, cost, accuracy, mode, new SpellEffect[] { new DamageEffect(min, max) });

    public static Spell Make(string id, string name, string school, int cost, double accuracy, TargetMode mode,
        params SpellEffect[] effects) => new(id, name, school, cost, accuracy, mode, effects);

    // ---- steps: build with new DuelStep.X(...) { Before = v, After = v } ----

    public static string[] Texts(IReadOnlyList<LogLine> lines) => lines.Select(l => l.ToString()).ToArray();
}
