using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>Everything two copies of the game say to each other. One message is one line of JSON.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "t")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Welcome), "welcome")]
[JsonDerivedType(typeof(Refused), "refused")]
[JsonDerivedType(typeof(LobbyIs), "lobby")]
[JsonDerivedType(typeof(Pick), "pick")]
[JsonDerivedType(typeof(Start), "start")]
[JsonDerivedType(typeof(Choice), "choice")]
[JsonDerivedType(typeof(Gone), "gone")]
[JsonDerivedType(typeof(Print), "print")]
[JsonDerivedType(typeof(Disagree), "disagree")]
[JsonDerivedType(typeof(Done), "done")]
[JsonDerivedType(typeof(Bye), "bye")]
[JsonDerivedType(typeof(Ping), "ping")]
[JsonDerivedType(typeof(Watch), "watch")]
[JsonDerivedType(typeof(Watching), "watching")]
[JsonDerivedType(typeof(Unwatch), "unwatch")]
[JsonDerivedType(typeof(Say), "say")]
[JsonDerivedType(typeof(Said), "said")]
[JsonDerivedType(typeof(Tentative), "tentative")]
[JsonDerivedType(typeof(Retract), "retract")]
[JsonDerivedType(typeof(Locked), "locked")]
[JsonDerivedType(typeof(TakeBackRefused), "takebackrefused")]
[JsonDerivedType(typeof(TakeBackTaken), "takebacktaken")]
[JsonDerivedType(typeof(SpeedWish), "speedwish")]
[JsonDerivedType(typeof(SpeedAsked), "speedasked")]
[JsonDerivedType(typeof(SpeedVote), "speedvote")]
[JsonDerivedType(typeof(SpeedSettled), "speedsettled")]
internal abstract record NetMessage
{
    // ---- joining ----
    /// <summary>Guest to host, first of all.</summary>
    public sealed record Hello(string Stamp, string Name, string? School, string? Badge = null, IReadOnlyDictionary<string, string>? Looks = null) : NetMessage;
    public sealed record Welcome(int You, LobbyState Lobby) : NetMessage;
    public sealed record Refused(string Why) : NetMessage;

    // ---- in the lobby ----
    public sealed record LobbyIs(LobbyState Lobby) : NetMessage;
    /// <summary>Guest to host: how I want to stand in the lobby, and my deck. Only the host gets it; the others see it when the duel starts.
    /// <paramref name="DraftReady"/>: in a draft, this person has picked all their packs (user, 0.8.4.1, item 7).</summary>
    public sealed record Pick(string? School, Seat Place, bool Ready, Deck? Deck = null, IReadOnlyList<WizardChoice>? Wizards = null, bool DraftReady = false, int? Team = null) : NetMessage;
    public sealed record Start(int Duel, DuelPlan Plan, Seat You) : NetMessage;

    // ---- in a duel; the host passes them on and fills in the place itself ----
    public sealed record Choice(int Duel, Seat Place, SeatChoice What) : NetMessage;
    public sealed record Gone(int Duel, Seat Place, bool Fled) : NetMessage;
    public sealed record Print(int Duel, Seat Place, int Round, ulong Value) : NetMessage;
    public sealed record Disagree(int Duel) : NetMessage;
    /// <summary>Guest to host: this person's duel is over and they are back. <paramref name="Winner"/>: the side that won, for a tournament; null
    /// when there is no result.</summary>
    public sealed record Done(int Duel, int? Winner = null) : NetMessage;

    // ---- the line ----
    /// <summary>Leaving on purpose.</summary>
    public sealed record Bye : NetMessage;
    /// <summary>Nothing to say, but still here.</summary>
    public sealed record Ping : NetMessage;

    /// <summary>A guest wants to watch a duel that goes on (user, 2026-12-05, item 12).</summary>
    public sealed record Watch(int Duel) : NetMessage;
    /// <summary>The host's answer: the plan and every choice so far. What comes later follows as <see cref="Choice"/> and <see cref="Gone"/>.</summary>
    public sealed record Watching(int Duel, DuelPlan Plan, IReadOnlyList<NetMessage> Past) : NetMessage;
    /// <summary>The guest does not watch any more.</summary>
    public sealed record Unwatch(int Duel) : NetMessage;

    // ---- multiplayer PvE take-back, host-as-judge (user 0.8.4.1, item 12; Coordinator 2026-12-07) ----
    // A person's terminal pick travels as a TENTATIVE (never straight into resolution), feeding the teammate preview. A take-back is a
    // RETRACTION. The host alone decides the lock: once every living person on a side holds a pick, it sends ONE Locked with the authoritative
    // picks, and only those resolve. A retraction that reaches the host after the lock is refused. So no race lets two computers resolve
    // different picks; nothing here decides from a clock or a hash.

    /// <summary>Guest to host: the person's tentative pick for a round, or a skip when they sit the round out (<paramref name="What"/> null:
    /// knocked out, stunned or resting). The host relays it to the person's teammates for the live preview and feeds its judge.</summary>
    public sealed record Tentative(int Duel, Seat Place, int Round, SeatChoice? What) : NetMessage;
    /// <summary>Guest to host: the person takes their tentative pick of this round back. Refused (see <see cref="TakeBackRefused"/>) when that
    /// side is already locked.</summary>
    public sealed record Retract(int Duel, Seat Place, int Round) : NetMessage;
    /// <summary>Host to everybody in the duel: the authoritative picks of one side for a round. Each computer resolves only these.</summary>
    public sealed record Locked(int Duel, int Team, int Round, IReadOnlyList<LockedPick> Picks) : NetMessage;
    /// <summary>Host to the one person: your take-back came too late, the side was already locked.</summary>
    public sealed record TakeBackRefused(int Duel, Seat Place) : NetMessage;
    /// <summary>Host to the one person: your take-back is taken, your side is still choosing. Until it (or the lock) comes the person's
    /// commands wait, so nothing they do after a take-back can change the duel before the host knows whether that take-back counts.</summary>
    public sealed record TakeBackTaken(int Duel, Seat Place) : NetMessage;

    // ---- speed vote, host-as-judge (user 0.8.4.1, item 9a/BD) ----
    // Speed is OUTSIDE the duel (it is <see cref="Settings.Speed"/>, never part of the plan or the rules), so none of this can change a duel.
    // A person in a duel with other people proposes a speed; the host asks every OTHER person in that duel (never a computer or a watcher). The
    // host alone settles it: once every asked person has agreed it tells everybody the new speed; one No or 15 s of silence keeps the old speed.

    /// <summary>Guest to host: this person wants the whole duel shown at this speed.</summary>
    public sealed record SpeedWish(int Duel, PlaySpeed Speed) : NetMessage;
    /// <summary>Host to the other people of the duel: <paramref name="From"/> wants this speed; answer with a <see cref="SpeedVote"/>.</summary>
    public sealed record SpeedAsked(int Duel, string From, PlaySpeed Speed) : NetMessage;
    /// <summary>Guest to host: this person's Yes or No to the speed that was asked.</summary>
    public sealed record SpeedVote(int Duel, bool Yes) : NetMessage;
    /// <summary>Host to everybody in the duel: the outcome. <paramref name="Applied"/> set = everybody shows at that speed now; null = the old
    /// speed stands (somebody said No, or the 15 s ran out).</summary>
    public sealed record SpeedSettled(int Duel, PlaySpeed? Applied) : NetMessage;

    // ---- chat (user, 2026-12-05): never part of a duel, so it can not change one ----
    /// <summary>Guest to host: a line for the lobby, or for the own team of the duel this person is in.</summary>
    public sealed record Say(ChatChannel Channel, string Text) : NetMessage;
    /// <summary>Host to guest: a line this person may read. The host fills in who said it.</summary>
    public sealed record Said(ChatLine Line) : NetMessage;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 16,
    };

    public byte[] ToLine() => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this, Json) + "\n");

    /// <summary>Null when the line is not a message.</summary>
    public static NetMessage? Parse(ReadOnlySpan<byte> line)
    {
        try { return JsonSerializer.Deserialize<NetMessage>(line, Json); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return null; }
    }
}

/// <summary>Which rules and cards this copy of the game has. Two copies can only duel when these are the same.</summary>
internal static class GameStamp
{
    public static string Value { get; } = Make();

    private static string Make()
    {
        // The id of a built assembly changes whenever its code or the cards inside it change.
        var parts = new[] { typeof(DuelEngine), typeof(ContentPack), typeof(DuelSession) }
            .Select(t => t.Assembly.ManifestModule.ModuleVersionId.ToString("N"));
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Concat(parts))))[..16];
    }
}
