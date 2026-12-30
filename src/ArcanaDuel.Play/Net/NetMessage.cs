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
[JsonDerivedType(typeof(RogueStart), "roguestart")]
[JsonDerivedType(typeof(RogueChoice), "roguechoice")]
[JsonDerivedType(typeof(RoguePathVote), "roguepath")]
[JsonDerivedType(typeof(RogueBoonPick), "rogueboon")]
[JsonDerivedType(typeof(RogueBoonVote), "rogueboonvote")]
[JsonDerivedType(typeof(RoguePairing), "roguepairing")]
[JsonDerivedType(typeof(RogueProgress), "rogueprogress")]
[JsonDerivedType(typeof(RogueResult), "rogueresult")]
[JsonDerivedType(typeof(RoguePool), "roguepool")]
[JsonDerivedType(typeof(RogueReady), "rogueready")]
[JsonDerivedType(typeof(RogueGo), "roguego")]
[JsonDerivedType(typeof(RogueAbort), "rogueabort")]
[JsonDerivedType(typeof(RogueVoteSeen), "roguevoteseen")]
[JsonDerivedType(typeof(MyGear), "mygear")]
[JsonDerivedType(typeof(GearFile), "gearfile")]
[JsonDerivedType(typeof(HaveGear), "havegear")]
[JsonDerivedType(typeof(GearLeftOut), "gearleftout")]
[JsonDerivedType(typeof(RogueLeft), "rogueleft")]
[JsonDerivedType(typeof(RogueBack), "rogueback")]
[JsonDerivedType(typeof(RogueFight), "roguefight")]
[JsonDerivedType(typeof(RogueReturn), "roguereturn")]
[JsonDerivedType(typeof(Away), "away")]
[JsonDerivedType(typeof(BackIn), "backin")]
[JsonDerivedType(typeof(CareerWelcome), "careerwelcome")]
[JsonDerivedType(typeof(CareerMine), "careermine")]
[JsonDerivedType(typeof(CareerWalks), "careerwalks")]
[JsonDerivedType(typeof(CareerGo), "careergo")]
[JsonDerivedType(typeof(CareerTouch), "careertouch")]
[JsonDerivedType(typeof(CareerNo), "careerno")]
[JsonDerivedType(typeof(CareerWorldIs), "careerworld")]
[JsonDerivedType(typeof(CareerPeople), "careerpeople")]
[JsonDerivedType(typeof(CareerStart), "careerstart")]
[JsonDerivedType(typeof(CareerDone), "careerdone")]
[JsonDerivedType(typeof(CareerSettled), "careersettled")]
[JsonDerivedType(typeof(SpeedShown), "speedshown")]
[JsonDerivedType(typeof(SpeedsDiffer), "speedsdiffer")]
[JsonDerivedType(typeof(SpeedPick), "speedpick")]
[JsonDerivedType(typeof(CareerSells), "careersells")]
[JsonDerivedType(typeof(CareerBuys), "careerbuys")]
[JsonDerivedType(typeof(CareerBought), "careerbought")]
[JsonDerivedType(typeof(CareerWantsIn), "careerwantsin")]
[JsonDerivedType(typeof(CareerJoin), "careerjoin")]
[JsonDerivedType(typeof(LaneMine), "lanemine")]
[JsonDerivedType(typeof(LaneBegins), "lanebegins")]
[JsonDerivedType(typeof(LanePuts), "laneputs")]
[JsonDerivedType(typeof(LanePlays), "laneplays")]
[JsonDerivedType(typeof(LaneGivesUp), "lanegivesup")]
[JsonDerivedType(typeof(LaneBack), "laneback")]
[JsonDerivedType(typeof(LaneAsk), "laneask")]
[JsonDerivedType(typeof(LanePrint), "laneprint")]
[JsonDerivedType(typeof(LaneWaits), "lanewaits")]
[JsonDerivedType(typeof(LaneOver), "laneover")]
[JsonDerivedType(typeof(LaneSpeed), "lanespeed")]
[JsonDerivedType(typeof(LanePaces), "lanepaces")]
internal abstract record NetMessage
{
    // ---- joining ----
    /// <summary>Guest to host, first of all.</summary>
    public sealed record Hello(string Stamp, string Name, string? School, string? Badge = null, IReadOnlyDictionary<string, string>? Looks = null) : NetMessage
    {
        /// <summary>[task 7.7] The secret of a place in the run that is on (<see cref="RogueGo.Place"/>), from somebody who comes back. Null from everybody else.</summary>
        public string? Place { get; init; }
        /// <summary>[task 7.8] The highest floor they may start a run on.</summary>
        public int Reached { get; init; } = 1;
        /// <summary>Somebody who goes to a friend's career world, with the wizard they bring. Null in a lobby.</summary>
        public CareerVisitor? Career { get; init; }
    }

    // ---- a career world with friends (Careers/HostCareer, GuestCareer). The host's computer keeps the world; everybody keeps their own wizard. ----
    /// <summary>Host to guest: you are in. <paramref name="Secret"/> gives the place back after the line was lost. The card pools came before it in <paramref name="Chunks"/> chunks, or the guest's own are the same (0).</summary>
    public sealed record CareerWelcome(int You, string Secret, string Host, Careers.Career World, string At, string? Hash, int Chunks, bool Back) : NetMessage;
    /// <summary>Guest to host: my wizard as it is now.</summary>
    public sealed record CareerMine(Roguelike.Run Wizard) : NetMessage;
    /// <summary>Guest to host: where I stand, only to be shown, and whether something lies over my world so that no fight should pull me in.</summary>
    public sealed record CareerWalks(double X, double Z, bool LooksLeft, bool Walks, bool Busy) : NetMessage;
    public sealed record CareerGo(string Place) : NetMessage;
    /// <summary>Guest to host: I touched these enemies.</summary>
    public sealed record CareerTouch(Careers.CareerFightKind Kind, int Number) : NetMessage;
    /// <summary>Host to guest: that did not work. <paramref name="At"/>: where they are.</summary>
    public sealed record CareerNo(string Why, string At) : NetMessage;
    public sealed record CareerWorldIs(Careers.Career World) : NetMessage;
    public sealed record CareerPeople(IReadOnlyList<Careers.CareerFriend> People, IReadOnlyList<Careers.RunningFight> Fights) : NetMessage;
    /// <summary>Host to guest: a fight you are in. <paramref name="Past"/>: you are back in it, and this happened so far.</summary>
    public sealed record CareerStart(int Duel, Careers.CareerFight Fight, Seat You, IReadOnlyList<NetMessage>? Past = null) : NetMessage;
    /// <summary>Guest to host: my fight is over. <paramref name="Counts"/>: false when they fled or it broke off, so it says nothing about the others.</summary>
    public sealed record CareerDone(int Duel, bool Won, bool Counts) : NetMessage;
    /// <summary>Host to a guest who came back after the fight: how the others ended it.</summary>
    public sealed record CareerSettled(int Duel, bool Won) : NetMessage;
    /// <summary>A guest sold a spell card in the world's bazaar.</summary>
    public sealed record CareerSells(string Spell) : NetMessage;
    /// <summary>A guest wants a card somebody sold (<see cref="Careers.MarketCard.Id"/>), and the host's answer: it was still there, and is the guest's now.</summary>
    public sealed record CareerBuys(int Card) : NetMessage;
    public sealed record CareerBought(int Card, bool There) : NetMessage;
    /// <summary>A guest walked into the circle of a running fight (<see cref="Careers.RunningFight.Id"/>). The answer is <see cref="CareerStart"/> with the fight so far, or <see cref="CareerNo"/>.</summary>
    public sealed record CareerWantsIn(int Duel) : NetMessage;
    /// <summary>To everybody in a fight: somebody comes into it.</summary>
    public sealed record CareerJoin(int Duel, DuelJoin Join) : NetMessage;

    /// <param name="Back">[task 7.7] The host gave the place back: the run follows (<see cref="RogueReturn"/>).</param>
    public sealed record Welcome(int You, LobbyState Lobby, bool Back = false) : NetMessage;
    public sealed record Refused(string Why) : NetMessage;

    // ---- in the lobby ----
    public sealed record LobbyIs(LobbyState Lobby) : NetMessage;
    /// <summary>Guest to host: how I want to stand in the lobby, and my deck. Only the host gets it; the others see it when the duel starts.
    /// <paramref name="DraftReady"/>: in a draft, this person has picked all their packs (user, 0.8.4.1, item 7).</summary>
    public sealed record Pick(string? School, Seat Place, bool Ready, Deck? Deck = null, IReadOnlyList<WizardChoice>? Wizards = null, bool DraftReady = false, int? Team = null) : NetMessage
    {
        /// <summary>[task 7.8] <see cref="LobbyPerson.Reached"/> and <see cref="LobbyPerson.Take"/>.</summary>
        public int Reached { get; init; } = 1;
        public Roguelike.RunUpgrades? Take { get; init; }
        /// <summary>Which click of this guest it is, from 1 on.</summary>
        public int Number { get; init; }
    }
    /// <param name="Gear">The <see cref="HostGear.Hash"/> of the file its gear comes from; null = nobody wears gear of a set.</param>
    public sealed record Start(int Duel, DuelPlan Plan, Seat You, string? Gear = null) : NetMessage;

    // ---- in a duel; the host passes them on and fills in the place itself ----
    public sealed record Choice(int Duel, Seat Place, SeatChoice What) : NetMessage;
    public sealed record Gone(int Duel, Seat Place, bool Fled) : NetMessage;
    /// <summary>[2026-12-22] Host to everybody in a co-op fight: the line of the person in this place was lost, and the fight waits for them, this many seconds at the most. 0: not any more.</summary>
    public sealed record Away(int Duel, Seat Place, int Seconds) : NetMessage;
    /// <summary>[2026-12-22] Host to everybody in a co-op fight: somebody the computer played for is back in this place and chooses again from this round on.</summary>
    public sealed record BackIn(int Duel, Seat Place, int Round) : NetMessage;
    public sealed record Print(int Duel, Seat Place, int Round, ulong Value) : NetMessage;
    public sealed record Disagree(int Duel) : NetMessage;
    /// <summary>Guest to host: this person's duel is over and they are back. <paramref name="Winner"/>: the side that won, for a tournament; null
    /// when there is no result.</summary>
    public sealed record Done(int Duel, int? Winner = null) : NetMessage;

    // ---- the line ----
    /// <summary>Leaving on purpose.</summary>
    public sealed record Bye : NetMessage;
    /// <summary>Nothing to say, but still here.</summary>
    public sealed record Ping : NetMessage
    {
        /// <summary>[2026-12-22] For the log of the lines: the sender's clock, which comes back in <see cref="Echo"/> (0 = no answer is wanted), and for how many seconds the sender's game stood still since its last ping.</summary>
        public long At { get; init; }
        public long Echo { get; init; }
        public double Stood { get; init; }
    }

    /// <summary>A guest wants to watch a duel that goes on (user, 2026-12-05, item 12).</summary>
    public sealed record Watch(int Duel) : NetMessage;
    /// <summary>The host's answer: the plan and every choice so far. What comes later follows as <see cref="Choice"/> and <see cref="Gone"/>.</summary>
    public sealed record Watching(int Duel, DuelPlan Plan, IReadOnlyList<NetMessage> Past, string? Gear = null) : NetMessage;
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
    // At the start (user 2026-12-23): every screen says its speed; when they differ, everybody picks one for all (<see cref="SpeedTable"/>).
    /// <summary>Guest to host: the duel is on this person's screen now, at this speed.</summary>
    public sealed record SpeedShown(int Duel, PlaySpeed Speed) : NetMessage;
    /// <summary>Host to everybody in the duel: you show it at different speeds, pick one for all. Sent again after every pick.</summary>
    public sealed record SpeedsDiffer(int Duel, IReadOnlyList<SpeedOf> People, int Seconds) : NetMessage;
    /// <summary>Guest to host: this person's pick for everybody.</summary>
    public sealed record SpeedPick(int Duel, PlaySpeed Speed) : NetMessage;

    // ---- a roguelike run in a lobby (0.8.4.3, E9): only CHOICES travel; every computer reconstructs the whole run from (seed + choices) via RunContest/RunCoop/Runs.
    // The host draws the one shared run SEED and the player roster (host-authoritative, they travel in RogueStart); everything derived from them — the map, the
    // rewards offered, the boon 3-offers, the PvP pairing — is RE-COMPUTED the same way on every computer (RunSeeds.For purposes), never sent, never from a clock
    // or a hash order. The host keeps the run save; a player who leaves is played by the computer (its substitute choices are seeded, so every computer agrees).
    // These are the wire contracts; the live host/guest dispatch of a run session is a later worker (seams in the E9-W4 report). Append-only: new records at the end. ----

    /// <summary>Host to all: a roguelike run begins. <paramref name="Seed"/> is the one shared run seed the host drew (host-authoritative, travels — every map, reward,
    /// boon-offer and pairing is reconstructed from it); <paramref name="Mode"/> the sub-mode; <paramref name="Players"/> the stable player roster (lobby ids; a leaver
    /// stays in, played by the computer, E9-q4). <paramref name="Run"/> is the run id (as a duel id is).</summary>
    public sealed record RogueStart(int Run, int Seed, RoguelikeMode Mode, IReadOnlyList<int> Players) : NetMessage
    {
        /// <summary>[F1] The hex SHA-256 of the host's roguelike pool bytes that drive this run (null = today's built-in pack, no pool). Append-safe: an old message
        /// with no field deserializes to null = built-in.</summary>
        public string? PoolHash { get; init; }

        /// <summary>[F1] How many <see cref="RoguePool"/> chunks carry the host's pool bytes (0 = built-in, none sent). Append-safe: an old message deserializes to 0.</summary>
        public int Chunks { get; init; }

        /// <summary>[F3/G20] For a RESUME (host only, F-q19): each roster player's SAVED run (keyed by their lobby id in <see cref="Players"/>), so every computer rebuilds the run from the SAME
        /// inputs the start used (seed/pool/roster) and then restores the saved state — the run travels as choice-derived data, never a local file, so every computer reconstructs the identical run.
        /// Null = a fresh start (the default; append-safe). The party returns to Choosing at each player's saved node.</summary>
        public IReadOnlyList<RogueSave>? Saves { get; init; }

        /// <summary>[task 7.8] The floor everybody starts on, and what each player bought for this run (nobody = null). A resume has neither.</summary>
        public int Floor { get; init; } = 1;
        public IReadOnlyList<RogueTake>? Takes { get; init; }
    }

    /// <summary>[task 7.8] What one player of a starting run takes along (<see cref="RogueStart.Takes"/>).</summary>
    public sealed record RogueTake(int Player, Roguelike.RunUpgrades Take);

    /// <summary>[F3/G20] One player's saved run carried in a resume (<see cref="RogueStart.Saves"/>): the player's lobby id and their saved <see cref="Roguelike.Run"/>.</summary>
    public sealed record RogueSave(int Player, Roguelike.Run Run);

    /// <summary>Guest to host (relayed to the others): a player's CHOICE at a node of their run — which reward/bazaar/chest/deck/gear/story/path they picked
    /// (<paramref name="Kind"/>), by id (<paramref name="Picked"/>; a node id as text for a <see cref="RogueChoiceKind.Path"/>). Every computer applies it to its own
    /// reconstruction (Runs/Rewards/Bazaar). The host fills in whose choice it is, never the sender.
    /// <para><paramref name="Player"/> (0.8.4.3, E9, W7, ruling E9-q18) is the lobby id of the player the choice belongs to, so a per-player reward/chest pick can be
    /// attributed on the wire and applied to THAT player's run on every computer. Append-safe: an old message with no field deserializes to 0 (the host); the host
    /// STAMPS the real sender on relay (as a duel pick is host-attributed, not taken from the sender). A <see cref="RogueChoiceKind.Path"/> is the host's resolved party
    /// path, where it is unused.</para></summary>
    public sealed record RogueChoice(int Run, int NodeId, RogueChoiceKind Kind, string Picked) : NetMessage
    {
        /// <summary>The lobby id of the player this choice belongs to (host-stamped on relay). 0 = the host (and the default for an old message).</summary>
        public int Player { get; init; }
    }

    /// <summary>Guest to host: a co-op player's vote for the next node (<paramref name="NodeId"/>, one of <see cref="Roguelike.Runs.NextNodes"/>). The host resolves the
    /// party's path with <see cref="Roguelike.RunCoop.ResolvePathVote"/> (host tie-break) and the winning node travels back in a <see cref="RogueChoice"/> of kind
    /// <see cref="RogueChoiceKind.Path"/>, so every computer moves the party to the same node.</summary>
    public sealed record RoguePathVote(int Run, int NodeId) : NetMessage;

    /// <summary>Host to every guest (P1, 0.8.4.4): the host accepted <paramref name="Player"/>'s vote for <paramref name="NodeId"/> (a lobby id; the host's own vote too, a changed vote
    /// replaces the old one), so every computer can draw who voted for which room. Display only: the party's road is still resolved by the host and travels as a
    /// <see cref="RogueChoice"/> of kind <see cref="RogueChoiceKind.Path"/>. Always sent before that choice, so a guest clears the markers with the move.</summary>
    public sealed record RogueVoteSeen(int Run, int Player, int NodeId) : NetMessage;

    /// <summary>Guest to host (relayed): a competitive player's boon pick from the three offered at a PvP round (<see cref="Roguelike.RunContest.OffersFor"/>). The host
    /// validates it is one of the three; it becomes the recipient's active boon. Winner picks a Good for the loser; loser picks a Bad for the winner.
    /// <para><paramref name="Chooser"/> (0.8.4.3, E9, W10) is the lobby id of the player who PICKED (host-stamped on relay, so a guest cannot pick as someone else). The recipient
    /// is the chooser's pair opponent (<see cref="Roguelike.RunPvPPairing.OpponentOf"/>), derived on every computer, so no recipient field travels. Append-safe: an old message
    /// deserializes to 0 (the host).</para></summary>
    public sealed record RogueBoonPick(int Run, int Round, string BoonId) : NetMessage
    {
        /// <summary>The lobby id of the player who picked (host-stamped on relay). 0 = the host (and the default for an old message).</summary>
        public int Chooser { get; init; }
    }

    /// <summary>Guest to host: a voter's vote for the odd-one-out's boon at a PvP round (<paramref name="Recipient"/> the odd one out, <paramref name="BoonId"/> one of
    /// their three). The host tallies every vote with <see cref="Roguelike.RunContest.ResolveVote"/> (tie broken by the seed), so the result need not travel.
    /// <para><paramref name="Voter"/> (0.8.4.3, E9, W10) is the lobby id of the voter (host-stamped on relay, so a guest cannot vote as someone else). Append-safe: an old message
    /// deserializes to 0 (the host).</para></summary>
    public sealed record RogueBoonVote(int Run, int Round, int Recipient, string BoonId) : NetMessage
    {
        /// <summary>The lobby id of the voter (host-stamped on relay). 0 = the host (and the default for an old message).</summary>
        public int Voter { get; init; }
    }

    /// <summary>Host to all: the authoritative PvP pairing for a round (<see cref="Roguelike.RunContest.Pair"/>). It is a pure function of the shared seed, the round and
    /// the roster — every computer reconstructs the same one — but the host sends it too (host-as-judge), so a late or confused guest need not recompute it.</summary>
    public sealed record RoguePairing(int Run, int Round, IReadOnlyList<RoguePair> Duels, int? OddOneOut) : NetMessage;

    /// <summary>Guest to host (relayed to all): a competitive player's run-LEVEL progress report (0.8.4.3, E9, W10, ruling E9-q33), under Model A — each player drives their
    /// OWN PvE run locally and reports up. <paramref name="ReachedRound"/> ≥ 0 means they have ARRIVED at that PvP round's gate (<see cref="Roguelike.RunContest.RoundAfter"/>);
    /// &lt; 0 is a plain score/save update. <paramref name="Score"/> is their current score and <paramref name="Save"/> their current run (so every computer's scoreboard and PvP
    /// seat agree). The host stores the save per player (<see cref="Roguelike.RunStore"/>, E9-q17) and relays so every computer calls <see cref="ContestSession.ReportProgress"/>.
    /// <para><paramref name="Player"/> is the lobby id of the reporting player (host-stamped on relay, as a reward pick is — a guest cannot report for another). <paramref name="RunOver"/>
    /// marks their local run ended. Append-safe: an old message deserializes <paramref name="Player"/> to 0 (the host).</para></summary>
    public sealed record RogueProgress(int Run, int ReachedRound, Roguelike.PlayerScore Score, Roguelike.Run Save, bool RunOver = false) : NetMessage
    {
        /// <summary>The lobby id of the reporting player (host-stamped on relay). 0 = the host (and the default for an old message).</summary>
        public int Player { get; init; }
    }

    /// <summary>Host to all (host-as-judge, 0.8.4.3, E9, W10): the authoritative result of ONE PvP duel of the round, so every computer records it (a computer drives only its own
    /// duel, so the results of the others must reach it for the shared scoreboard and the boon award to agree). For a human pair, <paramref name="Winner"/> beat <paramref name="Loser"/>;
    /// for the odd one out (<paramref name="Odd"/> true), <paramref name="Winner"/> is the odd player and <paramref name="OddWon"/> whether they beat the computer. Each computer applies
    /// it idempotently (<see cref="ContestSession.RecordDuel"/>/<see cref="ContestSession.RecordOdd"/> ignore an already-recorded duel), so the player who fought it and already recorded
    /// from its own synced duel outcome is unaffected. The host learns each winner from the duel's own <see cref="Done"/> (no second source of truth).</summary>
    public sealed record RogueResult(int Run, int Round, int Winner, int Loser, bool Odd, bool OddWon) : NetMessage;

    // ---- chat (user, 2026-12-05): never part of a duel, so it can not change one ----
    /// <summary>Guest to host: a line for the lobby, or for the own team of the duel this person is in.</summary>
    public sealed record Say(ChatChannel Channel, string Text) : NetMessage;
    /// <summary>Host to guest: a line this person may read. The host fills in who said it.</summary>
    public sealed record Said(ChatLine Line) : NetMessage;

    // ---- [F1] the host's roguelike pool file drives an online run (v0844): the host reads its own pool bytes (App/Gl2D seam), the gate is the HASH of those bytes, and
    // every computer rebuilds the SAME run pack from them. A 2-phase barrier (distribute+verify, then commit) runs before the run begins, so a guest that cannot read the
    // host's pools aborts the run for everyone rather than diverging. Nothing here reads a guest's own file or the clock — only the host's bytes decide the pack. Append-only. ----

    /// <summary>Host to a seated guest: one chunk of the host's pool bytes. The WHOLE byte array is base64-encoded ONCE and that base64 STRING is split into fixed-size
    /// substrings; <paramref name="Data"/> is this substring, <paramref name="Chunk"/> its 0-based index and <paramref name="Chunks"/> the total. The guest reassembles by
    /// concatenating the substrings in <paramref name="Chunk"/> order and ONE <c>Convert.FromBase64String</c> (so no per-chunk base64 padding bug). A missing/short/corrupt set
    /// is treated as a read failure.</summary>
    public sealed record RoguePool(int Run, int Chunk, int Chunks, string Data) : NetMessage;

    /// <summary>Guest to host (host-stamps the sender): this computer has the run's pool pack. <paramref name="Hash"/> is the hex SHA-256 of the bytes it rebuilt, <c>"builtin"</c>
    /// for a built-in (no-pool) run, or null when it could not read the host's pools. The host matches it against the run's hash and begins only when every seated guest matches.</summary>
    public sealed record RogueReady(int Run, string? Hash) : NetMessage
    {
        /// <summary>[task 7.8] This player's file does not hold what they chose any more, so the run does not start.</summary>
        public bool CanNotPay { get; init; }
    }

    /// <summary>Host to the run's seated guests: everyone verified the same pool pack, begin the run now.</summary>
    public sealed record RogueGo(int Run) : NetMessage
    {
        /// <summary>[task 7.7] A secret of this guest's own for this run, sent to nobody else: with it their place is given back after their line was lost (<see cref="Hello.Place"/>).</summary>
        public string? Place { get; init; }
    }

    /// <summary>Host to the run's seated guests: a computer could not match the host's pools, so nobody begins. <paramref name="Why"/> is plain player-facing text.</summary>
    public sealed record RogueAbort(int Run, string Why) : NetMessage;

    // ---- [task 6.4] gear in duels. The ids of what everybody wears are in the plan; the pieces come from the host's pool file, which goes to a guest once, as RoguePool chunks,
    // and only when a duel needs it. ----

    /// <summary>Guest to host: all of my gearsets for one school (one message each, so a line stays small).</summary>
    public sealed record MyGear(string School, IReadOnlyList<GearSet> Sets) : NetMessage;

    /// <summary>Host to guest: the coming duel needs the gear of this file. <paramref name="Chunks"/> 0: do you have it? Else: here it is, the <see cref="RoguePool"/> chunks with
    /// the number <paramref name="Id"/> came before this.</summary>
    public sealed record GearFile(string Hash, int Id = 0, int Chunks = 0) : NetMessage;

    /// <summary>Guest to host, the answer to a <see cref="GearFile"/>.</summary>
    public sealed record HaveGear(string Hash, bool Has) : NetMessage;

    /// <summary>Host to guest: pieces of your sets that the host's game does not have, so you do not wear them.</summary>
    public sealed record GearLeftOut(IReadOnlyList<string> Ids) : NetMessage;

    /// <summary>[task 7.2] Host to guests: this player left the run with others (or their line was lost). Every computer stops waiting for them and lets the computer decide for them.</summary>
    public sealed record RogueLeft(int Run, int Player) : NetMessage;

    /// <summary>[task 7.7] Host to guests: a player who had left the run is back (the counterpart of <see cref="RogueLeft"/>). From this point of the order everybody waits for them again.</summary>
    public sealed record RogueBack(int Run, int Player) : NetMessage;

    /// <summary>[task 7.7] How the party's fight ended, by lobby id. Only for somebody who came back during it: everybody else reads it from their own finished duel.</summary>
    public sealed record RogueFight(int Run, bool Won, IReadOnlyDictionary<int, int> Health, IReadOnlyDictionary<int, int> Mana, bool Fell) : NetMessage
    {
        /// <summary>[task 7.9] Who fled it, with the health and mana they had then: they get nothing. A fight that was not won and has somebody here was left by the whole party (all fled, or a draw): the run goes on.
        /// A guest sends one of these when a fight of the party is over for them: its end as they saw it, or that they fled. The host needs it only when nobody at its own computer saw the end.</summary>
        public IReadOnlyList<int> Fled { get; init; } = Array.Empty<int>();
    }

    /// <summary>[task 7.7] Host to somebody who is back: their computer has everything now. The <see cref="RoguePool"/> chunks before it are the run's card pools (none = built-in, <paramref name="PoolHash"/> null) and then
    /// a <see cref="RunSoFar"/>; from here on they get every message in the same order as the others.</summary>
    public sealed record RogueReturn(int Run, string? PoolHash, int PoolChunks, int StateChunks) : NetMessage;

    // ---- a match of Monster Lanes (HostLobby.Lanes, GuestLobby.Lanes): the host's clock says how far everybody may go and what was played where ----
    /// <summary>Guest to host: the deck they bring.</summary>
    public sealed record LaneMine(Lanes.LaneDeck Deck) : NetMessage;
    /// <summary>Host to each: the match as it stands. <paramref name="Copy"/>: how often this guest got it; <paramref name="Secret"/> gives a player the place back after a lost line.</summary>
    public sealed record LaneBegins(Lanes.LaneStart All, int Copy, string? Secret) : NetMessage;
    /// <summary>Host to each, about ten a second.</summary>
    public sealed record LanePuts(int Match, int UpTo, IReadOnlyList<Lanes.LanePut> New) : NetMessage;
    /// <summary>Guest to host: a card into a lane. With its id, so that a late click never plays another card.</summary>
    public sealed record LanePlays(int Match, string Card, int Hand, int Lane, int Who = 0) : NetMessage;
    public sealed record LaneGivesUp(int Match) : NetMessage;
    /// <summary>Guest to host: back in the lobby.</summary>
    public sealed record LaneBack : NetMessage;
    /// <summary>Guest to host: the match that is on, please.</summary>
    public sealed record LaneAsk : NetMessage;
    /// <summary>Guest to host, now and then: a print of the board after a step.</summary>
    public sealed record LanePrint(int Match, int Copy, int At, ulong Value) : NetMessage;
    /// <summary>Host to each: somebody is waited for, replaced or back.</summary>
    public sealed record LaneWaits(int Match, Lanes.LaneAway Who) : NetMessage;
    /// <summary>Host to each: it ends before its time.</summary>
    public sealed record LaneOver(int Match, string Why) : NetMessage;
    /// <summary>Guest to host: how fast they would like it.</summary>
    public sealed record LaneSpeed(int Match, PlaySpeed Speed) : NetMessage;
    /// <summary>Host to each: how fast it goes, and what everybody has picked.</summary>
    public sealed record LanePaces(int Match, Lanes.LanePace Pace) : NetMessage;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 16,
    };

    /// <summary>[task 7.7] Something that is too long for one line, as the bytes that travel in chunks; and back. Throws when the bytes are none.</summary>
    internal static byte[] ToBytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Json);
    internal static T? FromBytes<T>(byte[] bytes) => JsonSerializer.Deserialize<T>(bytes, Json);

    public byte[] ToLine() => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this, Json) + "\n");

    /// <summary>Null when the line is not a message.</summary>
    public static NetMessage? Parse(ReadOnlySpan<byte> line)
    {
        try { return JsonSerializer.Deserialize<NetMessage>(line, Json); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return null; }
    }
}

/// <summary>The wizard somebody brings into a friend's career world, and the card pools they have (<see cref="Roguelike.RunPools.FromBytes"/>).</summary>
internal sealed record CareerVisitor(Roguelike.Run Wizard, string? Look, string? Pools);

/// <summary>Which kind of choice a <see cref="NetMessage.RogueChoice"/> carries (0.8.4.3, E9). New ones only at the end: the value travels.</summary>
public enum RogueChoiceKind
{
    /// <summary>The node the player moves to next (the <see cref="NetMessage.RogueChoice.Pick"/> is the node id as text). In co-op the host sends the resolved party path.</summary>
    Path,
    /// <summary>A reward pick after a fight (a card/gear id).</summary>
    Reward,
    /// <summary>A bazaar buy/sell (an item id).</summary>
    Bazaar,
    /// <summary>A treasure-chest pick.</summary>
    Chest,
    /// <summary>A deck edit (the chosen deck).</summary>
    Deck,
    /// <summary>A gear equip/unequip.</summary>
    Gear,
    /// <summary>A story's branch (the chosen option).</summary>
    Story,
    /// <summary>[W8] The player has finished the current non-fight node (the readiness-gate "done" signal): the party moves on once every present player has sent one. <see cref="NetMessage.RogueChoice.Picked"/> is unused.</summary>
    Leave,
    /// <summary>[task 7.2] The player pressed "Continue to floor N" after a floor's boss: the party goes on once every present player has. <see cref="NetMessage.RogueChoice.Picked"/> is unused.</summary>
    NextFloor,
    /// <summary>[task 7.9] Which item cards of the worn gear the player has out of the deck (<see cref="Roguelike.Run.ItemCardsOff"/>), one key a line.</summary>
    ItemCards,
    /// <summary>[task 7.9] The player has looked at their new cards: the stars go. <see cref="NetMessage.RogueChoice.Picked"/> is unused.</summary>
    SeenCards,
}

/// <summary>One 1v1 of a <see cref="NetMessage.RoguePairing"/>: the two players' lobby ids. A plain DTO so the pairing serializes as clean JSON (not a value tuple).</summary>
public sealed record RoguePair(int A, int B);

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
