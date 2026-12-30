using System.Globalization;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Every badge, which ones the player has and how far they are with the others; the one they wear, and the plate trims the badges unlocked: the Gl2D twin of the WPF
/// <c>BadgesPage</c>. A tap on Wear or on a trim goes to <c>dress</c>, which saves it and gives the player as they are now; the page is drawn again from that player.
/// Esc and the Menu board go to the main screen (<see cref="ScreenPage.MenuWanted"/>); a page shown alone closes on Esc.
/// </summary>
public sealed class BadgesPage : ScreenPage
{
    private readonly Func<Player, string?, IReadOnlyDictionary<string, string>?, Player> dress;
    private readonly StackPanel body = new() { MaxWidth = 1240 };
    private readonly TextBlock wearingText = PageParts.Text("", 18, Palette.Paper);
    private readonly Dictionary<string, PickButton> picks = new();
    private Player player;

    /// <summary>Back to where the player came from.</summary>
    public event Action? Closed;

    /// <param name="dress">Saves the badge and trims and gives the player as they are now.</param>
    public BadgesPage(Player player, Func<Player, string?, IReadOnlyDictionary<string, string>?, Player> dress)
    {
        (this.player, this.dress) = (player ?? throw new ArgumentNullException(nameof(player)), dress ?? throw new ArgumentNullException(nameof(dress)));
        if (NewLook.On)
        {
            Fill();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        BackButton = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        head.Children.Add(PageParts.Text("Badges", 28, Palette.Paper, bold: true));
        wearingText.Margin = new Thickness(24, 10, 0, 0);
        head.Children.Add(wearingText);
        Body.Children.Add(head);
        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);
        Fill();
    }

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get; private set; } = null!;

    /// <summary>[new look] The boards that are on the page, by the same names.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards { get; private set; } = new Dictionary<string, ActionButton>();

    private int tab;              // [new look] one of BookPages.BadgeTabs, and how far the badges are scrolled
    private double at;

    /// <summary>[new look] Opens a tab: one of <see cref="BookPages.BadgeTabs"/>.</summary>
    internal void Open(int which)
    {
        (tab, at) = (which, 0);
        Fill();
    }

    private void Lay()
    {
        Body.Children.Clear();
        Body.Children.Add(PaperView.Of(p => BookPages.BadgesOf(p, player, tab, at,
            new(Open, () => Closed?.Invoke(), Wear, Trim, to => at = to, BadgeRulesText, UnlocksText)), out var made));
        (Boards, BackButton) = (made.Buttons, made.Buttons["Back"]);
    }

    /// <summary>The player as they are now (after the last badge or trim was picked).</summary>
    public Player Player => player;

    /// <summary>What the heading says about the badge worn.</summary>
    public string Wearing => wearingText.Text;

    /// <summary>The Wear boards (<c>Wear.&lt;badge id&gt;</c>, only the badges the player has) and the trim boards (<c>Trim.&lt;school&gt;.plain</c> or <c>Trim.&lt;school&gt;.&lt;look id&gt;</c>),
    /// by the names the WPF page gives them to the automation.</summary>
    internal IReadOnlyDictionary<string, Element> Picks => NewLook.On
        ? Boards.Where(b => b.Key.StartsWith("Wear.", StringComparison.Ordinal) || b.Key.StartsWith("Trim.", StringComparison.Ordinal)).ToDictionary(b => b.Key, b => (Element)b.Value)
        : picks.ToDictionary(b => b.Key, b => (Element)b.Value);

    protected override void Leave() => Closed?.Invoke();

    private void Wear(string? badge)
    {
        player = dress(player, badge, player.Looks);
        Fill();
    }

    private void Trim(string school, string? look)
    {
        var looks = new Dictionary<string, string>(player.Looks ?? new Dictionary<string, string>());
        if (look is null) looks.Remove(school);
        else looks[school] = look;
        player = dress(player, player.Badge, looks);
        Fill();
    }

    private void Fill()
    {
        body.Children.Clear();
        picks.Clear();
        var worn = Badges.Worn(player);
        PageParts.Say(wearingText, worn is null ? "You wear no badge. Pick one you have." : $"You wear: {worn.Name}");
        if (NewLook.On)
        {
            Lay();
            OwnerHost?.InvalidateLayout();
            return;
        }
        var earned = Badges.EarnedBy(player).Select(b => b.Id).ToHashSet();
        var count = PageParts.Text($"You have {earned.Count} of {Badges.All.Count}. The one you wear shows under your name in every duel, for everybody.", 16, bottom: 6);
        count.Margin = new Thickness(22, 0, 0, 6);
        body.Children.Add(count);
        var rules = PageParts.Text(BadgeRulesText, 15, "#cfe0d8", bottom: 6);
        rules.Margin = new Thickness(22, 0, 0, 6);
        body.Children.Add(rules);

        Section("Rank", Badges.All.Where(b => b.Id.StartsWith("rank.", StringComparison.Ordinal)), earned, worn);
        Section("Tournaments", Badges.All.Where(b => b.Id.StartsWith("tournament.", StringComparison.Ordinal)), earned, worn);
        foreach (var school in Palette.SchoolOrder)
            Section($"{Palette.SchoolName(school)} streaks (best so far: {Badges.BestStreak(player, school)} in a row)", Badges.All.Where(b => b.School == school), earned, worn, school);
        Section($"Damage (biggest hit: {Badges.DamageDone(player).ToString("N0", CultureInfo.InvariantCulture)})", Badges.All.Where(b => b.Id.StartsWith("damage.", StringComparison.Ordinal)), earned, worn);
        Section($"Healing (biggest heal: {Badges.HealingDone(player).ToString("N0", CultureInfo.InvariantCulture)})", Badges.All.Where(b => b.Id.StartsWith("heal.", StringComparison.Ordinal)), earned, worn);
        Section("Feats", Badges.All.Where(b => b.Id.StartsWith("feat.", StringComparison.Ordinal)), earned, worn);
        Section("Boss fights", Badges.All.Where(b => b.Id.StartsWith("boss.", StringComparison.Ordinal)), earned, worn);
        Section("Roguelike", Badges.All.Where(b => b.Id.StartsWith("rogue.", StringComparison.Ordinal)), earned, worn);
        Section("Gear sets", Badges.All.Where(b => b.Id.StartsWith("gear.", StringComparison.Ordinal)), earned, worn);
        Section("Career", Badges.All.Where(b => b.Id.StartsWith("career.", StringComparison.Ordinal)), earned, worn);
        Trims();
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Which duels count (user, 0.8.4.1, item 4).</summary>
    internal const string BadgeRulesText = "Only duels against Hard computers and against people count. Badges you earned before update 0.8.4.1 stay yours, except those for damage and healing: they go by one hit now.";

    /// <summary>What a badge's trim is, with how rare it is when it has a rarity.</summary>
    internal static string UnlocksText(PlateLook look) =>
        $"Unlocks the {look.Name.ToLowerInvariant()}{(look.Rarity is { } r ? $", {(r.StartsWith("u", StringComparison.Ordinal) ? "an" : "a")} {r} trim," : "")} for {(look.School is null ? "every school" : Palette.SchoolName(look.School))}.";

    private void Section(string heading, IEnumerable<Badge> badges, HashSet<string> earned, Badge? worn, string? school = null)
    {
        var title = PageParts.Text(heading, 19, school is null ? Palette.Paper : Palette.SchoolColour(school), bold: true);
        title.Margin = new Thickness(22, 10, 0, 4);
        body.Children.Add(title);
        var row = new WrapPanel { Margin = new Thickness(14, 0, 14, 0) };
        foreach (var badge in badges) row.Children.Add(Tile(badge, earned.Contains(badge.Id), worn?.Id == badge.Id));
        body.Children.Add(row);
    }

    private Element Tile(Badge badge, bool have, bool wearing)
    {
        var all = new StackPanel();
        all.Children.Add(PageParts.Text(badge.Name, 17, have ? "#ffe7a6" : "#8fa6a0", bold: true));
        all.Children.Add(PageParts.Text(badge.How, 14, have ? Palette.Paper : "#8fa6a0"));
        if (badge.Look is { } id && Badges.FindLook(id) is { } look)
        {
            var unlocks = PageParts.Text(UnlocksText(look), 13, "#cfe0d8");
            unlocks.Margin = new Thickness(0, 3, 0, 0);
            all.Children.Add(unlocks);
        }
        if (have)
        {
            var wear = new PickButton(wearing ? "Wearing" : "Wear", 70, wearing ? "Click to take it off." : "Wear this badge under your name.") { On = wearing };
            wear.Margin = new Thickness(0, 6, 0, 0);
            wear.HorizontalAlignment = HorizontalAlignment.Left;
            wear.Padding = new Thickness(10, 4, 10, 5);
            wear.Tapped += () => Wear(wearing ? null : badge.Id);
            picks[$"Wear.{badge.Id}"] = wear;
            all.Children.Add(wear);
        }
        return new Border
        {
            Width = 280, MinHeight = 96, Margin = new Thickness(6), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(12),
            Background = have ? GlTheme.FeltDeep : GlTheme.Brush("#173537"), BorderThickness = new Thickness(wearing ? 2.4 : 1.2),
            BorderBrush = GlTheme.Brush(wearing ? Sketch.Rim : have ? "#8a7a4a" : "#2c4a4c"), Child = all,
        };
    }

    private void Trims()
    {
        var heading = PageParts.Text("Plate trims", 19, Palette.Paper, bold: true);
        heading.Margin = new Thickness(22, 14, 0, 2);
        body.Children.Add(heading);
        var about = PageParts.Text("Some badges unlock a trim for your name plate. Pick one for each school.", 15);
        about.Margin = new Thickness(22, 0, 0, 6);
        body.Children.Add(about);
        foreach (var school in Palette.SchoolOrder)
        {
            var row = new WrapPanel { Margin = new Thickness(22, 2, 14, 2) };       // many trims wrap to a second line
            var name = PageParts.Text(Palette.SchoolName(school), 16, Palette.SchoolColour(school), bold: true);
            name.Width = 90;
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            var open = Badges.LooksFor(player, school);
            string? now = Badges.WornLook(player, school)?.Id;
            row.Children.Add(Choice("Plain", now is null, () => Trim(school, null), $"Trim.{school}.plain"));
            foreach (var look in open) row.Children.Add(Choice(look.Name, now == look.Id, () => Trim(school, look.Id), $"Trim.{school}.{look.Id}", look));
            if (open.Count == 0)
            {
                var none = PageParts.Text("No trims yet.", 14);
                none.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(none);
            }
            body.Children.Add(row);
        }
    }

    private Element Choice(string text, bool on, Action tapped, string id, PlateLook? look = null)
    {
        var pick = new PickButton(text, 60, null) { On = on, Padding = new Thickness(10, 4, 10, 5) };
        pick.Tapped += tapped;
        picks[id] = pick;
        if (look is null) return pick;
        var both = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0) };
        both.Children.Add(new Border
        {
            Width = 22, Height = 16, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = GlTheme.Brush("#f3e4c0"), BorderBrush = GlTheme.Brush(look.Edge), BorderThickness = new Thickness(3),
        });
        both.Children.Add(pick);
        return both;
    }
}
