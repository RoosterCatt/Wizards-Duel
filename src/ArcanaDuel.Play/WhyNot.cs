using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>
/// Why something cannot be done right now, in plain words, or null when it can. The screen shows the words on a button
/// that is switched off. The checks are the ones the engine makes; the session still has the last word.
/// <para>Whose turn it is: pass <c>session.IsChoosing</c> as <c>isChoosing</c> when you have it. Without it the view's
/// <see cref="DuelView.Acting"/> is used (the player's seat means the player is choosing).</para>
/// </summary>
public static class WhyNot
{
    public const string NotYourTurn = "Not your turn";
    public const string YouAreDown = "You are down";
    public const string NotInHand = "That card is not in your hand";
    public const string NotEnoughPips = "Not enough pips";
    public const string NotEnoughMana = "Not enough mana";
    public const string NoTarget = "No one to aim at";
    public const string NoTeammate = "You have no teammate for it";
    public const string NoMinion = "You have no minion";
    public const string NoEnemyMinion = "They have no minion";
    public const string NoPlace = "No free place for a minion";
    public const string NoEmptySlot = "No empty slot";
    public const string NoTreasure = "No treasure cards left";
    public const string NoCardForIt = "No card in your hand it fits on";
    public const string DoesNotFit = "It does not fit on that card";
    public const string DoNotGoTogether = "These two cards do not go together";
    public const string OnlyForFusing = "In PvP only for fusing";
    public const string DrawnThisTurn = "Not on the turn it was drawn";

    /// <summary>Casting a card in the hand, or picking up an enchant to put it on another one.</summary>
    public static string? Cast(DuelView view, int cardId, bool? isChoosing = null)
    {
        if (Turn(view, isChoosing) is { } turn) return turn;
        var card = view.Hand.FirstOrDefault(c => c.Id == cardId);
        if (card is null) return NotInHand;
        if (card.Spell.IsEnchant) return Enchanting.Fits(view, cardId).Count == 0 ? NoCardForIt : null;
        if (card.OnlyForFusing) return OnlyForFusing;
        if (!card.CanPay) return card.TooLittleMana ? NotEnoughMana : NotEnoughPips;
        if (card.Spell.OnlySummons && !view.HasPlaceFor(view.Player.Seat)) return NoPlace;
        var options = Targeting.For(view, card);
        if (card.Spell.Mode == TargetMode.OwnMinion && options.Affected.Count == 0 && options.Choices.Count == 0) return NoMinion;   // several: a choice (item 8)
        if (card.Spell.Mode == TargetMode.EnemyMinion && options.Choices.Count == 0) return NoEnemyMinion;
        if (card.Spell.Mode == TargetMode.OtherAlly && options.Choices.Count == 0) return NoTeammate;
        if (options.NeedsChoice && options.Choices.Count == 0) return NoTarget;
        if (!options.NeedsChoice && options.Affected.Count == 0) return NoTarget;
        return null;
    }

    /// <summary>Putting an enchant on another card of the hand.</summary>
    public static string? Enchant(DuelView view, int enchantId, int onId, bool? isChoosing = null)
    {
        if (Turn(view, isChoosing) is { } turn) return turn;
        if (view.Hand.All(c => c.Id != enchantId) || view.Hand.All(c => c.Id != onId)) return NotInHand;
        return Enchanting.Fits(view, enchantId).Contains(onId) ? null : DoesNotFit;
    }

    /// <summary>Making one card out of two of the hand.</summary>
    public static string? Fuse(DuelView view, int aId, int bId, bool? isChoosing = null)
    {
        if (Turn(view, isChoosing) is { } turn) return turn;
        if (view.Hand.All(c => c.Id != aId) || view.Hand.All(c => c.Id != bId)) return NotInHand;
        return Fusing.Into(view, aId, bId) is null ? DoNotGoTogether : null;
    }

    /// <summary>Discarding a card. <paramref name="drawnThisTurn"/> is the treasure cards drawn this turn, if known.</summary>
    public static string? Discard(DuelView view, int cardId, IReadOnlyCollection<int>? drawnThisTurn = null, bool? isChoosing = null)
    {
        if (Turn(view, isChoosing) is { } turn) return turn;
        var card = view.Hand.FirstOrDefault(c => c.Id == cardId);
        if (card is null) return NotInHand;
        if (card.IsTreasure && drawnThisTurn is not null && drawnThisTurn.Contains(cardId)) return DrawnThisTurn;
        return null;
    }

    /// <summary>Drawing a treasure card.</summary>
    public static string? DrawTreasure(DuelView view, bool? isChoosing = null)
    {
        if (Turn(view, isChoosing) is { } turn) return turn;
        if (view.Hand.Count >= CardPiles.MaxHand) return NoEmptySlot;
        if (view.SideCount <= 0) return NoTreasure;
        return null;
    }

    /// <summary>Passing the turn.</summary>
    public static string? Pass(DuelView view, bool? isChoosing = null) => Turn(view, isChoosing);

    /// <summary>Fleeing works at any moment, so this is always null. The screen asks first.</summary>
    public static string? Flee(DuelView view) => null;

    private static string? Turn(DuelView view, bool? isChoosing)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Player.IsDefeated) return YouAreDown;
        bool yours = isChoosing ?? view.Acting == view.Player.Seat;
        return yours ? null : NotYourTurn;
    }
}
