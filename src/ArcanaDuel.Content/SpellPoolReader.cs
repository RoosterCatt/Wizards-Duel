using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// Reads a single spell (the roguelike pool editor's <c>spells.edited</c> / <c>spells.custom</c> entries, which carry the same shape as the card file's
/// <c>spells</c> array) with the SAME mapper the card file uses — <see cref="ContentPackMapper.MapSpell"/> — so there is only ever one spell parser, mirroring
/// <see cref="GearPoolReader"/>. <see cref="ArcanaDuel.Play"/>'s <c>RunPools</c> deserialises the file's spell objects into <see cref="SpellDto"/> and calls this.
/// <para>Unlike gear (whose mapper is null-safe), <see cref="ContentPackMapper.MapSpell"/> dereferences required fields (pipCost, accuracy, targetMode, effects) and
/// would throw on a malformed DTO, so this reader validates FIRST with <see cref="ContentPackValidator.ValidateSpell"/> — the smallest validator seam that checks one
/// spell — and returns null on any failure, which the caller skips. The seam skips the school cross-check (no pack context here), which <see cref="ContentPackMapper.MapSpell"/>
/// never needs; the website's editor already constrains the school to a real one.</para>
/// </summary>
public static class SpellPoolReader
{
    /// <summary>The <see cref="Spell"/> for this DTO, exactly as the content loader would build it, or null for a null/empty id or name or ANY validation failure (a malformed entry the
    /// caller skips so the rest still read). The returned spell is NOT yet re-leveled to its website lane — the caller does that with <see cref="ReLeveled"/> after the merge.</summary>
    public static Spell? Read(SpellDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (dto.Id is null or "" || dto.Name is null or "") return null;
        return ContentPackValidator.ValidateSpell(dto).Count == 0 ? ContentPackMapper.MapSpell(dto) : null;
    }

    /// <summary>[E7b/U41] Re-levels merged roguelike spells to their website lanes by the SAME E7 overlay as every pooled card (<see cref="ContentPackMapper.WithLevels"/>): a spell whose id
    /// (or whose version's base id) is in <paramref name="cardLanes"/> takes its lane as <see cref="Spell.Level"/> (and <see cref="Spell.PvPLevel"/> when that stays a valid flag); a spell in no
    /// pool keeps its authored level the way an unpooled card does. The rule lives only in <see cref="ContentPackMapper.WithLevels"/>; this is the public seam onto it for <c>RunPools</c>.</summary>
    public static IReadOnlyList<Spell> ReLeveled(IReadOnlyList<Spell> spells, IReadOnlyDictionary<string, int> cardLanes)
    {
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(cardLanes);
        return ContentPackMapper.WithLevels(spells.ToList(), null, cardLanes);
    }
}
