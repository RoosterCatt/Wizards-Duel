using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>What the ring shows while a spell is on its way.</summary>
public static class CastViews
{
    /// <summary>Until the spell lands everybody looks as before, only the pips are paid already.</summary>
    public static DuelView UntilContact(DuelStep.Cast step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var now = step.After.Wizards.FirstOrDefault(w => w.Seat == step.Caster);
        return step.Before with
        {
            Acting = step.After.Acting, TurnOrder = step.After.TurnOrder, Round = step.After.Round,
            Wizards = step.Before.Wizards.Select(w => now is not null && w.Seat == step.Caster && now.AllPips <= w.AllPips && now.ShadowPips <= w.ShadowPips
                ? w with { PlainPips = now.PlainPips, PowerPips = now.PowerPips, SchoolPips = now.SchoolPips, ShadowPips = now.ShadowPips } : w).ToArray(),
        };
    }
}
