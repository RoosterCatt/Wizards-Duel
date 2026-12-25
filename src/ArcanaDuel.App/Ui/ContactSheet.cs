using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// Renders a contact sheet per cast kind (single attack, attack on all, heal, shield, fizzle, drain): one PNG that is an
/// eight-frame strip sampling the cast animation at even points, so the card fly-up, the school-colour effect shape, the
/// target reaction and the big number can all be judged side by side, and each kind seen to look different. The animation
/// is driven deterministically by advancing the <see cref="CircleView"/>'s own cast progress — no wall clock — rendered
/// off-screen with the same <see cref="RenderTargetBitmap"/> technique as <see cref="Shots"/>.
/// </summary>
public static class ContactSheet
{
    private const int FrameW = 940, FrameH = 580;   // each frame is wide enough to read a flying card and the number
    private const int Cols = 4, Rows = 2, Frames = Cols * Rows;
    private const double Pad = 16, TitleH = 36, LabelH = 24;

    private sealed record Scenario(string File, string Title, int SideSize, Seat Acting,
        IReadOnlyList<WizardView> Wizards, DuelStep.Cast Step);

    public static int Run(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            _ = Application.Current ?? new Application();

            foreach (var s in All())
                RenderSheet(s, Path.Combine(folder, s.File + ".png"));

            Console.WriteLine($"Wrote contact sheets to {folder}");
            return 0;
        }
        catch (Exception ex)
        {
            AppPaths.LogError("--contactsheets", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    // ---- the one-sheet render ----

    private static void RenderSheet(Scenario s, string path)
    {
        var frames = new RenderTargetBitmap[Frames];
        var cv = new CircleView { Width = FrameW, Height = FrameH, Background = Theme.Felt };
        var view = View(s.Wizards, s.SideSize, s.Acting);
        cv.Show(view, s.SideSize, Array.Empty<Seat>(), s.Acting);
        Layout(cv, FrameW, FrameH);
        cv.BeginCast(s.Step);

        for (int i = 0; i < Frames; i++)
        {
            double t = i / (double)(Frames - 1);
            cv.SetCastProgress(t);
            cv.UpdateLayout();
            var bmp = new RenderTargetBitmap(FrameW, FrameH, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(cv);
            frames[i] = bmp;
        }
        cv.ClearCast();

        double totalW = Pad + Cols * (FrameW + Pad);
        double totalH = Pad + TitleH + Rows * (FrameH + LabelH + Pad);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Theme.Brush("#12302f"), null, new Rect(0, 0, totalW, totalH));
            dc.DrawText(Text(s.Title, 24, Palette.Paper, bold: true), new Point(Pad, Pad));
            for (int i = 0; i < Frames; i++)
            {
                int col = i % Cols, row = i / Cols;
                double x = Pad + col * (FrameW + Pad);
                double y = Pad + TitleH + row * (FrameH + LabelH + Pad);
                var cell = new Rect(x, y, FrameW, FrameH);
                dc.DrawImage(frames[i], cell);
                dc.DrawRectangle(null, new Pen(Theme.Brush("#2a5d5e"), 1.5), cell);
                double t = i / (double)(Frames - 1);
                dc.DrawText(Text($"frame {i + 1}/{Frames}   t={t:0.00}", 15, "#cfe6da", bold: true), new Point(x + 5, y + FrameH + 3));
            }
        }
        var comp = new RenderTargetBitmap((int)totalW, (int)totalH, 96, 96, PixelFormats.Pbgra32);
        comp.Render(dv);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(comp));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    // ---- the scenarios ----

    private static IReadOnlyList<Scenario> All() => new[]
    {
        SingleAttack(), AttackAll(), Heal(), Shield(), Fizzle(), Drain(),
        Of<BladeEffect>("blade", "Blade", "fire", false), Of<TrapEffect>("trap", "Trap", "myth", true), Of<WeaknessEffect>("weakness", "Weakness", "ice", true),
        Of<HotEffect>("over-time", "Over time", "life", false), Of<AuraEffect>("aura", "Aura and the rest", "balance", false), Of<StunEffect>("stun", "Stun", "storm", true),
    };

    /// <summary>A card of the game that does this, one that does no damage if there is one.</summary>
    private static Scenario Of<T>(string file, string title, string school, bool onEnemy) where T : SpellEffect
    {
        var caster = new Seat(0, 0);
        var target = new Seat(1, 0);
        var wiz = new[] { Wiz(caster, "Aric Emberkin", school, 1493, 1493, true), Wiz(target, "Bryn Frostvar", school == "ice" ? "fire" : "ice", 2019, 2019, false) };
        var all = ArcanaDuel.Content.SampleContent.StarterPack.Spells.Where(s => s.AllEffects.FirstOrDefault() is T && !s.IsEnchant).OrderBy(s => s.IsDamaging).ThenBy(s => s.AllEffects.Count()).ToArray();
        var spell = all.FirstOrDefault(s => s.SchoolId == school) ?? all[0];
        return new Scenario("contact-" + file, title, 1, caster, wiz, Cast(caster, spell, CastOutcome.Resolved, 0, Hit(onEnemy ? target : caster)));
    }

    private static Scenario SingleAttack()
    {
        var caster = new Seat(0, 0); var target = new Seat(1, 0);
        var wiz = new[]
        {
            Wiz(caster, "Aric Emberkin", "fire", 1493, 1493, true),
            Wiz(target, "Bryn Frostvar", "ice", 1601, 2019, false),
        };
        var spell = new Spell("fire.cinder-strike", "Cinder Strike", "fire", 3, 0.85, TargetMode.SingleEnemy, new[] { new DamageEffect(418) });
        var step = Cast(caster, spell, CastOutcome.Resolved, 0, Hit(target, damage: 418, crit: true));
        return new Scenario("contact-single-attack", "Single attack to one enemy (Fire, critical)", 1, caster, wiz, step);
    }

    private static Scenario AttackAll()
    {
        var caster = new Seat(0, 0);
        var wiz = new[]
        {
            Wiz(caster, "Dara Galecrest", "storm", 1200, 1200, true),
            Wiz(new Seat(1, 0), "Bryn Frostvar", "ice", 1700, 2019, false),
            Wiz(new Seat(1, 1), "Fenn Grimmel", "death", 1200, 1774, false),
            Wiz(new Seat(1, 2), "Gale Sandoval", "balance", 1500, 1853, false),
        };
        var spell = new Spell("storm.thunderhead-verdict", "Thunderhead Verdict", "storm", 4, 0.80, TargetMode.AllEnemies, new[] { new DamageEffect(255) });
        var step = Cast(caster, spell, CastOutcome.Resolved, 0,
            Hit(new Seat(1, 0), damage: 255), Hit(new Seat(1, 1), damage: 240), Hit(new Seat(1, 2), damage: 255));
        return new Scenario("contact-attack-all", "Attack on every enemy (Storm)", 3, caster, wiz, step);
    }

    private static Scenario Heal()
    {
        var caster = new Seat(0, 0);
        var wiz = new[]
        {
            Wiz(caster, "Ezren Thornbrook", "life", 820, 1980, true),
            Wiz(new Seat(1, 0), "Bryn Frostvar", "ice", 2019, 2019, false),
        };
        var spell = new Spell("life.springwell", "Springwell", "life", 3, 1.0, TargetMode.SelfOrAlly, new[] { new HealEffect(560) });
        var step = Cast(caster, spell, CastOutcome.Resolved, 0, Hit(caster, healing: 560));
        return new Scenario("contact-heal", "Heal rising on the subject (Life)", 1, caster, wiz, step);
    }

    private static Scenario Shield()
    {
        var caster = new Seat(0, 0);
        var wiz = new[]
        {
            Wiz(caster, "Bryn Frostvar", "ice", 2019, 2019, true),
            Wiz(new Seat(1, 0), "Aric Emberkin", "fire", 1493, 1493, false),
        };
        var spell = new Spell("ice.hailcloak", "Hailcloak", "ice", 1, 1.0, TargetMode.Self, new[] { new ShieldEffect(0.70, new[] { "fire" }) });
        var step = Cast(caster, spell, CastOutcome.Resolved, 0, Hit(caster));
        return new Scenario("contact-shield", "Shield settling on the subject (Ice)", 1, caster, wiz, step);
    }

    private static Scenario Fizzle()
    {
        var caster = new Seat(0, 0); var target = new Seat(1, 0);
        var wiz = new[]
        {
            Wiz(caster, "Aric Emberkin", "fire", 1493, 1493, true),
            Wiz(target, "Bryn Frostvar", "ice", 2019, 2019, false),
        };
        var spell = new Spell("fire.cinder-strike", "Cinder Strike", "fire", 3, 0.75, TargetMode.SingleEnemy, new[] { new DamageEffect(418) });
        var step = Cast(caster, spell, CastOutcome.Fizzled, 0);   // no hits: the spell sputtered
        return new Scenario("contact-fizzle", "Fizzle: the spell sputters, no number (Fire)", 1, caster, wiz, step);
    }

    private static Scenario Drain()
    {
        var caster = new Seat(0, 0); var target = new Seat(1, 0);
        var wiz = new[]
        {
            Wiz(caster, "Fenn Grimmel", "death", 900, 1774, true),
            Wiz(target, "Ezren Thornbrook", "life", 1400, 1980, false),
        };
        var spell = new Spell("death.marrow-leech", "Marrow Leech", "death", 4, 0.85, TargetMode.SingleEnemy,
            new[] { new DamageEffect(360) { DrainPercent = 0.5 } });
        var step = Cast(caster, spell, CastOutcome.Resolved, casterHealing: 180, Hit(target, damage: 360, drained: 180));
        return new Scenario("contact-drain", "Drain: out to the enemy, back to the caster (Death)", 1, caster, wiz, step);
    }

    // ---- builders ----

    private static WizardView Wiz(Seat seat, string name, string school, int hp, int max, bool player) =>
        new(seat, name, school, 50, hp, max, 2, 1, Array.Empty<CombatantEffect>(), hp <= 0, player);

    private static DuelView View(IReadOnlyList<WizardView> wiz, int side, Seat acting) =>
        new(3, 0, DuelFormat.PvPAlternating, wiz.Select(w => w.Seat).ToArray(), acting, wiz,
            Array.Empty<CardView>(), 8, 4);

    private static CastHit Hit(Seat target, int damage = 0, int healing = 0, int drained = 0, bool crit = false, bool blocked = false) =>
        new(target, damage, healing, drained, crit, blocked, StunBlocked: false, Defeated: false, Revived: false,
            Gained: Array.Empty<CombatantEffect>(), Lost: Array.Empty<CombatantEffect>());

    private static DuelStep.Cast Cast(Seat caster, Spell spell, CastOutcome outcome, int casterHealing, params CastHit[] hits)
    {
        var dummy = View(new[] { Wiz(caster, "x", spell.SchoolId, 1, 1, true) }, 1, caster);
        return new DuelStep.Cast(caster, spell, IsTreasure: false, outcome, hits, casterHealing) { Before = dummy, After = dummy };
    }

    // ---- render helpers ----

    private static void Layout(FrameworkElement element, int w, int h)
    {
        var size = new Size(w, h);
        for (int i = 0; i < 2; i++) { element.Measure(size); element.Arrange(new Rect(size)); element.UpdateLayout(); }
    }

    private static FormattedText Text(string s, double size, string hex, bool bold)
    {
        var tf = new Typeface(Theme.Heading, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, size, Theme.Brush(hex), 1.0);
    }
}
