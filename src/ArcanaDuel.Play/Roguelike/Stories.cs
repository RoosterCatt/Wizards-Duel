using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What a story choice can give. Every kind is a reward the run has already: nothing, gold (a win's), XP (a campfire's), health (a campfire's), a card reward (a win's) or a pack (a dungeon's).</summary>
public enum StoryRewardKind { Nothing, Gold, Xp, Heal, CardPick, Pack }

/// <summary>
/// The reward behind a choice, kept as a kind and one number that means what the kind says: <see cref="StoryRewardKind.Gold"/> the number of enemies' gold
/// (<see cref="RunEvents.GoldBase"/> + the node's level each), <see cref="StoryRewardKind.Xp"/> the number of enemies' XP (<see cref="Runs.FormulaXp"/> of a regular enemy at the node's level), <see cref="StoryRewardKind.Heal"/>
/// the share of the maximum health. The other kinds have no number. The player never sees it before choosing: a choice's label does not say what it gives.
/// </summary>
public sealed record StoryReward(StoryRewardKind Kind, decimal Amount = 0)
{
    public static readonly StoryReward None = new(StoryRewardKind.Nothing);
    public static readonly StoryReward Card = new(StoryRewardKind.CardPick);
    public static readonly StoryReward CardPack = new(StoryRewardKind.Pack);
    public static StoryReward Gold(int enemies) => new(StoryRewardKind.Gold, enemies);
    public static StoryReward Xp(int enemies) => new(StoryRewardKind.Xp, enemies);
    public static StoryReward Heal(decimal share) => new(StoryRewardKind.Heal, share);

    /// <summary>The kind of reward in two or three words, for a page that shows what a choice gave ("Gold", "Experience", "Health", "A card to pick", "A pack of 5 cards", "Nothing").
    /// Wording only: what the choice gave, and how much, is in <see cref="StoryResult.Words"/>.</summary>
    public string Name => Kind switch
    {
        StoryRewardKind.Gold => "Gold", StoryRewardKind.Xp => "Experience", StoryRewardKind.Heal => "Health", StoryRewardKind.CardPick => "A card to pick",
        StoryRewardKind.Pack => RunRewards.PackTitle(Rewards.PackSize), _ => "Nothing",
    };
}

/// <summary>One of a story's three choices: the line on its button, what the story says happens, and the reward.</summary>
public sealed record StoryChoice(string Label, string Result, StoryReward Reward);

/// <summary>A short story of a question mark (spec 5.6): its text and its three choices.</summary>
public sealed record Story(string Id, string Title, string Intro, IReadOnlyList<StoryChoice> Choices);

/// <summary>What a chosen reward did: <see cref="Step"/> (the run with the node finished and the reward in it; hand it to the window's normal step, which shows the card reward and the
/// level picks), <see cref="Words"/> (what happened, and what it gave, in plain words) and <see cref="Cards"/> (the cards a pack gave: they are already in the run).</summary>
public sealed record StoryResult(StepResult Step, string Words, IReadOnlyList<Spell> Cards);

/// <summary>
/// The stories of the question mark and what their choices do. <see cref="MysteryOutcome.StorySeed"/> picks the story (<see cref="For"/>), <see cref="Resolve"/> applies a choice
/// through the code a win, a campfire and a dungeon already use; a screen only shows the story and passes the click. The story texts are ours (the Drudge's world); the numbers
/// are the run's own (gold of one or two enemies, the XP of one or two enemies, up to a campfire's rest, a card reward, one pack).
/// </summary>
public static class Stories
{
    private static StoryChoice C(string label, string result, StoryReward reward) => new(label, result, reward);
    private static Story S(string id, string title, string intro, StoryChoice a, StoryChoice b, StoryChoice c) => new(id, title, intro, new[] { a, b, c });

    /// <summary>[ours] Every story, in the order <see cref="For"/> counts them. Each has three choices; 14 stories, and every reward is [ours] too: a little gold (one or two
    /// enemies' worth), 1 enemy's XP, 30% health (60% once), a card reward (4 times), a pack (once), and nothing (about a third of the choices).</summary>
    public static IReadOnlyList<Story> All { get; } = new[]
    {
        S("doormat", "The Doormat Who Sneezed",
            "A doormat shaped like a sleeping dog lies in front of a crooked door. It sneezes, and the dust it throws up settles into a small arrow.",
            C("Follow the dust arrow", "The arrow points at a loose tile. Under it, somebody's lunch money has been waiting a very long time.", StoryReward.Gold(1)),
            C("Scratch the doormat behind its ears", "It purrs, which is odd for a doormat. A warm, fuzzy feeling spreads through you.", StoryReward.Heal(0.30m)),
            C("Step over it quietly", "The doormat dreams on. You feel a little rude, and that is all.", StoryReward.None)),

        S("kettles", "The Tea-Kettle Tribunal",
            "Three kettles sit on a stump and argue about whose turn it is to whistle. They see you and fall silent. 'You. Judge.'",
            C("Rule for the red kettle", "The red kettle whistles so proudly that it teaches you a trick or two about breathing out.", StoryReward.Xp(1)),
            C("Rule for the blue kettle", "The red kettle boils over in protest and the whole court is soaked in steam. Nobody thanks you.", StoryReward.None),
            C("Pour yourself a cup and say nothing", "The tea is the right sort of strong. The kettles pretend not to notice.", StoryReward.Heal(0.30m))),

        S("receipt", "The Rented Spook's Receipt",
            "A receipt is stuck to a tree with a pin. 'Haunting, one night, overdue. Signed: R. Spook (rented).' There is a faint, embarrassed moaning nearby.",
            C("Fold the receipt into your hat", "It is a very ordinary receipt. The moaning gets a little louder and then gives up.", StoryReward.None),
            C("Hand it back to the Spook, with an apology", "A pale hand pushes something into yours before it vanishes: a card it was meant to deliver.", StoryReward.Card),
            C("Read it out loud in a spooky voice", "The Spook is so flattered that it pays you its whole tip jar.", StoryReward.Gold(1))),

        S("intern", "The Gravel Sphinx Intern",
            "A very young sphinx made of gravel blocks the road. It is on its first day and holds the riddle card upside down. 'What walks on four legs... I think?'",
            C("Answer 'a candle'", "It checks the back of the card, goes pale, and lets you pass with a rattle of apologetic pebbles. You learned something from the riddle itself.", StoryReward.Xp(1)),
            C("Answer 'a potato'", "A silence. The intern, in a panic, decides that a potato must be right and hands you the prize purse meant for winners.", StoryReward.Gold(2)),
            C("Offer to hold the card the right way up", "The intern is moved. It thanks you for a long time, and the road is blocked for a long time, and that is all.", StoryReward.None)),

        S("candles", "The Candlewick Parade",
            "A line of tiny candles marches on the spot, singing off-key. The last one in line is yawning and falling behind.",
            C("Join the line and march", "Left, right, left. By the end of the song you feel as if you have trained for a week.", StoryReward.Xp(1)),
            C("Blow out the last candle", "It sulks, and the parade does not like it. Nothing is gained and you step out of line.", StoryReward.None),
            C("Carry the sleepy one in your hat", "It leaves a warm drip of wax on your sleeve, which strangely closes a scratch or two.", StoryReward.Heal(0.30m))),

        S("bunnybank", "The Dust Bunny Bank",
            "A dust bunny in a very small hat guards a very small vault under a bookcase. 'Branch is open,' it whispers. 'Do not tell the other bunnies.'",
            C("Ask for a loan", "The bunny counts out lint coins that turn out to be coins after all, and it makes you promise to say nothing.", StoryReward.Gold(2)),
            C("Open an account with a button", "It stamps your button and hands you a passbook. The passbook is a card.", StoryReward.Card),
            C("Sneeze on the vault", "The whole branch is lost in a dust storm. When it clears the bunny is gone, and so is the bookcase's good mood.", StoryReward.None)),

        S("knight", "The Tin-Foil Knight's Compliment Duel",
            "A knight in foil armor clangs his spoon on a rock. 'I challenge thee to a duel of compliments! First to run out of nice things to say loses!'",
            C("Praise his shiny helmet", "He is so touched that he takes the helmet off, and so you see his smile. It does you good.", StoryReward.Heal(0.30m)),
            C("Praise his horse (a broom)", "The broom bows. The knight bows. You are given the honor of the road, and a lesson in manners.", StoryReward.Xp(1)),
            C("Say you like his sword (a spoon)", "He weeps into the spoon. A rusty tear falls on the road and nothing else happens.", StoryReward.None)),

        S("pirate", "The Pebble Pirate's Map",
            "A pebble in a tiny eyepatch hands you a map drawn on a leaf. 'X marks the spot,' it says. 'Probably. I drew it in a hurry.'",
            C("Dig where the X is", "Under a flat stone: a bundle of cards, all tied in ribbon. The pirate had hidden its whole share.", StoryReward.CardPack),
            C("Dig where the leaf is torn", "You dig for an hour and find a spoon. It is not even a good spoon.", StoryReward.None),
            C("Trade the map to a squirrel", "The squirrel pays in coins, and in complaints, and then runs off with your map.", StoryReward.Gold(1))),

        S("bugle", "The Honking Bugle's Concert",
            "A bugle practices on a milestone, and every honk makes a small coin hop out of somebody's pocket. It has not noticed you.",
            C("Honk back on a cabbage", "The bugle is astonished. You trade breath control for an hour, and both of you learn something.", StoryReward.Xp(1)),
            C("Clap politely", "It bows so low that its tip jar falls over. You help pick it up and keep what rolled under your boot.", StoryReward.Gold(1)),
            C("Cover your ears and run", "Honk. Honk. Honk-honk. The echo follows you for a mile, and that is all.", StoryReward.None)),

        S("courier", "The Flaming Courier's Missing Letter",
            "A courier whose hair is on fire (it is meant to be) turns out every pocket. 'I had a letter! It was very important and slightly singed!'",
            C("Help him search his hat", "Inside the hat lies the letter, and inside the letter, a card for whoever finds it.", StoryReward.Card),
            C("Tell him it is in his other pocket", "It is. He thanks you by running a dozen laps round you and showing you how to stay on your feet.", StoryReward.Xp(1)),
            C("Sit on the mailbox and hum", "He finds the letter anyway, and runs. You are left with a warm mailbox and a good seat.", StoryReward.None)),

        S("pickpocket", "The Sleepy Pickpocket",
            "A pickpocket fell asleep on his feet with his hand in your coat. He mumbles, 'Sorry... only borrowing... nap first...'",
            C("Slip a coin into his hand", "He dreams of being honest, which is a rare and expensive dream. In the morning, so to speak, he pays you back twice over.", StoryReward.Gold(2)),
            C("Wake him with a sneeze", "You both jump. He runs, and so do you, and nothing is gained or lost.", StoryReward.None),
            C("Hum him a lullaby", "You doze on the next bench for a moment as well, and rise feeling much better than the road deserves.", StoryReward.Heal(0.60m))),

        S("missus", "The Late Missus Drudge's Garden",
            "Behind a gate that is not there stands a ghost with a trowel, tending a row of turnips. 'He never visits,' she says, to no one. 'Grimble never visits.'",
            C("Help her water the turnips", "She gives you a bowl of turnip soup. It is better than it has any right to be.", StoryReward.Heal(0.30m)),
            C("Ask her about Grimble", "She tells you three useful things about his habits, and complains about all the others at length.", StoryReward.Xp(1)),
            C("Pick a turnip without asking", "She bonks you on the head with the trowel. You gain a turnip and lose a little dignity, which is no gain.", StoryReward.None)),

        S("monitor", "The One-Eyed Hall Monitor's Pass",
            "A hall monitor with a single, very large eye stands in an open corridor that leads nowhere. 'Hall pass?' it asks. You do not have one.",
            C("Show it a leaf and say it is a pass", "It studies the leaf for a very long time and then hands you a coin for the trouble of making it feel useful.", StoryReward.Gold(1)),
            C("Salute smartly", "The eye shines. It puts you through a short drill, and you leave a little sharper than you came.", StoryReward.Xp(1)),
            C("Stand there until the bell rings", "There is no bell. There has never been a bell. You stand there for a while.", StoryReward.None)),

        S("doorman", "The Thundercloud Doorman",
            "A small thundercloud in a doorman's coat stands at an open door and sprinkles anyone who comes near. 'By invitation only,' it grumbles, 'and I forgot the list.'",
            C("Say you are on the list", "It shrugs, rumbles, and lets you in. Inside the coat check there is a card nobody has come to claim.", StoryReward.Card),
            C("Tip it with a joke", "It laughs so hard it rains on its own shoes. A few coins fall out of its pockets as it hops about.", StoryReward.Gold(1)),
            C("Wait politely in the drizzle", "You wait, and you get wet, and nothing happens. Politeness is its own reward, you tell yourself.", StoryReward.None)),
    };

    /// <summary>The story the seed picks: always the same one for the same seed (a roll of <see cref="SeededRandom"/>, never the clock).</summary>
    public static Story For(int storySeed) => All[(int)(new SeededRandom(storySeed).NextDouble() * All.Count)];

    /// <summary>The story of a question mark that rolled <see cref="MysteryKind.Story"/>.</summary>
    public static Story For(MysteryOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Kind != MysteryKind.Story) throw new ArgumentException($"A {outcome.Kind} outcome has no story.", nameof(outcome));
        return For(outcome.StorySeed);
    }

    /// <summary>
    /// The player picks choice <paramref name="choice"/> (0 to 2) of the story <paramref name="storySeed"/> picks, at <paramref name="node"/>. The reward is given through the code the
    /// run already has: gold is (<see cref="RunEvents.GoldBase"/> + node level) for each enemy of the reward; XP is <see cref="Runs.FormulaXp"/> of a regular enemy at the node's level for each enemy, through
    /// <see cref="RunLevels.Gain"/> (the levels reached are in <see cref="StepResult.LevelsReached"/>, one card offer each); health is <see cref="RunEvents.Heal"/>; a card reward is
    /// <see cref="StepResult.OffersReward"/> (the window shows it as it shows a win's); a pack is <see cref="Rewards.Pack"/>, all five cards kept (<see cref="Runs.WithCards"/>).
    /// The node is finished in every case.
    /// </summary>
    public static StoryResult Resolve(Run run, MapNode node, ContentPack pack, int storySeed, int choice, bool addToDeck = false, string? packKind = null, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        var story = For(storySeed);
        if (choice < 0 || choice >= story.Choices.Count) throw new ArgumentOutOfRangeException(nameof(choice), choice, "A story has choices 0 to 2.");
        var picked = story.Choices[choice];
        var reward = picked.Reward;
        var done = RunEvents.Finished(run, node);
        switch (reward.Kind)
        {
            case StoryRewardKind.Nothing:
                return new StoryResult(Plain(done), picked.Result, Array.Empty<Spell>());
            case StoryRewardKind.Gold:
                int gold = (int)reward.Amount * (RunEvents.GoldBase + node.Level);
                return new StoryResult(Plain(done with { Gold = done.Gold + gold }), $"{picked.Result} You gain {gold} gold.", Array.Empty<Spell>());
            case StoryRewardKind.Xp:
                long xp = (long)reward.Amount * Runs.FormulaXp(RoguelikeKind.Regular, node.Level);
                var (gained, levels) = RunLevels.Gain(done, xp, levelUps: levelUps);
                string up = levels.Count == 0 ? "" : $" You reach level {levels[^1]}!";
                return new StoryResult(new StepResult(gained, RunOver: false, OffersReward: false) { LevelsReached = levels }, $"{picked.Result} You gain {xp} XP.{up}", Array.Empty<Spell>());
            case StoryRewardKind.Heal:
                var healed = RunEvents.Heal(done, reward.Amount);
                int back = healed.Health - done.Health;
                string health = back > 0 ? $" You get {back} health back." : " You were not hurt, so it changes nothing.";
                return new StoryResult(Plain(healed), picked.Result + health, Array.Empty<Spell>());
            case StoryRewardKind.CardPick:
                return new StoryResult(new StepResult(done, RunOver: false, OffersReward: true), $"{picked.Result} A reward of spell cards is yours to take.", Array.Empty<Spell>());
            case StoryRewardKind.Pack:
                // [U26] The player first chooses a pack kind (the screen passes it); the pack stays 5 cards (Rewards.PackOfKind). Without a chosen kind (no screen) the whole-pool pack is kept.
                var cards = packKind is { } chosenKind
                    ? Rewards.PackOfKind(run, pack, chosenKind, RunSeeds.For(run.Seed, run.Arc, node.Id, "story-pack-" + chosenKind))
                    : Rewards.Pack(run, pack, RunSeeds.For(run.Seed, run.Arc, node.Id, "story-pack"));
                string names = cards.Count == 0 ? " No card fits you yet." : $" {cards.Count} cards join your collection: {string.Join(", ", cards.Select(c => c.Name))}.";
                return new StoryResult(Plain(Runs.GainCards(done, cards, pack, Runs.DefaultDestination(addToDeck))), picked.Result + names, cards);
            default:
                throw new ArgumentOutOfRangeException(nameof(reward), reward.Kind, "Not a reward of a story.");
        }
    }

    private static StepResult Plain(Run run) => new(run, RunOver: false, OffersReward: false);
}
