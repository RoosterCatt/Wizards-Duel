using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [F1a] The website pool file is the game's built-in default: <see cref="SampleContent.DefaultRoguePoolBytes"/> is an embedded snapshot of it, parsed by the SAME <see cref="RunPools.Parse"/> a
/// Documents file goes through. The three snapshots (this one, <c>card-lanes.json</c>, <c>universal-pool.json</c>) are made from one file and must agree. Each rule has a control that fails if it breaks.
/// </summary>
public class DefaultRoguePoolTests
{
    private static RunPools DefaultPools() =>
        RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))
        ?? throw new InvalidOperationException("the embedded default pool did not parse");

    private static Dictionary<string, int> EmbeddedCardLanes()
    {
        using var stream = typeof(SampleContent).Assembly.GetManifestResourceStream("ArcanaDuel.Content.card-lanes.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, int>>(stream)!;
    }

    [Fact]
    public void The_embedded_default_parses_through_RunPools_Parse_and_is_not_empty()
    {
        var bytes = SampleContent.DefaultRoguePoolBytes;
        Assert.True(bytes.Length > 100_000);                          // the real website file (~670 KB), not a stub
        Assert.NotNull(RunPools.Parse(Encoding.UTF8.GetString(bytes)));
        // CONTROL: the parse is not vacuous - the same call on junk gives null.
        Assert.Null(RunPools.Parse("{ this is not json"));
    }

    [Fact]
    public void The_default_card_lanes_equal_the_embedded_card_lanes_json_so_the_snapshots_agree()
    {
        var fromDefault = DefaultPools().CardLanes();
        var embedded = EmbeddedCardLanes();
        Assert.True(embedded.Count > 900);
        Assert.Equal(embedded.Count, fromDefault.Count);
        foreach (var (id, lane) in embedded) Assert.Equal(lane, fromDefault[id]);

        // So the default solo pack levels every card exactly as the built-in pack does.
        var solo = SampleContent.PackWithLanes(fromDefault);
        foreach (var s in SampleContent.StarterPack.Spells)
        {
            Assert.Equal(s.Level, solo.Spell(s.Id).Level);
            Assert.Equal(s.PvPLevel, solo.Spell(s.Id).PvPLevel);
        }

        // CONTROL: one moved lane is seen as a difference (the comparison can fail).
        var moved = new Dictionary<string, int>(fromDefault);
        string first = moved.Keys.First();
        moved[first] = moved[first] + 1;
        Assert.NotEqual(embedded[first], moved[first]);
    }

    [Fact]
    public void The_default_run_pack_has_the_files_gear_pools_while_the_plain_StarterPack_has_none()
    {
        var pools = DefaultPools();
        var runPack = RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);

        var attached = RunPools.Of(runPack);
        Assert.NotNull(attached);
        Assert.True(attached!.HasGearPools);

        // CONTROL: the built-in pack carries no pools at all, so a screen that falls back to it has no pool-driven rules.
        Assert.Null(RunPools.Of(SampleContent.StarterPack));
    }

    [Fact]
    public void DefaultRoguePoolBytes_hands_out_a_copy_every_call_so_the_cache_cannot_be_changed()
    {
        var a = SampleContent.DefaultRoguePoolBytes;
        var b = SampleContent.DefaultRoguePoolBytes;
        Assert.NotSame(a, b);
        Assert.Equal(a, b);

        byte first = a[0];
        a[0] = (byte)(first ^ 0xFF);                                  // a caller trashes its copy ...
        Assert.Equal(first, SampleContent.DefaultRoguePoolBytes[0]);  // ... the next caller still gets the real bytes
        Assert.NotEqual(a[0], SampleContent.DefaultRoguePoolBytes[0]);
    }
}
