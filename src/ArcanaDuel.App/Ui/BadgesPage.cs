using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Every badge, which ones the player has and how far they are with the others; the one they wear, and the plate trims the badges
/// unlocked (user, 2026-12-05, items 15 and 15a).</summary>
internal sealed class BadgesPage : Grid
{
    private Player _player;
    private readonly Func<Player, string?, IReadOnlyDictionary<string, string>?, Player> _dress;
    private readonly StackPanel _body = new() { MaxWidth = 1240 };
    private readonly TextBlock _wearing = PageParts.Text("", 18, Palette.Paper);

    public event Action? Closed;

    /// <param name="dress">Saves the badge and trims and gives the player as they are now.</param>
    public BadgesPage(Player player, Func<Player, string?, IReadOnlyDictionary<string, string>?, Player> dress)
    {
        (_player, _dress) = (player, dress);
        Background = Sketch.Felt;
        if (NewLook.On)
        {
            Fill();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text("Badges", 28, Palette.Paper, bold: true));
        _wearing.Margin = new Thickness(24, 10, 0, 0);
        head.Children.Add(_wearing);
        Children.Add(head);
        var scroll = PageParts.Scroll(_body, VerticalAlignment.Top);
        SetRow(scroll, 1);
        Children.Add(scroll);
        Fill();
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    internal Player Player => _player;

    private void Wear(string? badge)
    {
        _player = _dress(_player, badge, _player.Looks);
        Fill();
    }

    private void Trim(string school, string? look)
    {
        var looks = new Dictionary<string, string>(_player.Looks ?? new Dictionary<string, string>());
        if (look is null) looks.Remove(school);
        else looks[school] = look;
        _player = _dress(_player, _player.Badge, looks);
        Fill();
    }

    private int _tab;              // [new look] one of BookPages.BadgeTabs, and how far the badges are scrolled
    private double _at;

    private void Lay()
    {
        if (IsKeyboardFocusWithin) Focus();         // the keys stay with the page when what is on it changes
        Children.Clear();
        Children.Add(PaperView.Of(p => BookPages.BadgesOf(p, _player, _tab, _at,
            new(tab => { (_tab, _at) = (tab, 0); Lay(); }, () => Closed?.Invoke(), Wear, Trim, at => _at = at, BadgeRulesText, UnlocksText))));
    }

    private void Fill()
    {
        if (NewLook.On) { Lay(); return; }
        _body.Children.Clear();
        var worn = Badges.Worn(_player);
        _wearing.Text = worn is null ? "You wear no badge. Pick one you have." : $"You wear: {worn.Name}";
        var earned = Badges.EarnedBy(_player).Select(b => b.Id).ToHashSet();
        _body.Children.Add(PageParts.Text($"You have {earned.Count} of {Badges.All.Count}. The one you wear shows under your name in every duel, for everybody.", 16, bottom: 6)
            .With(t => t.Margin = new Thickness(22, 0, 0, 6)));
        _body.Children.Add(PageParts.Text(BadgeRulesText, 15, "#cfe0d8", bottom: 6).With(t => t.Margin = new Thickness(22, 0, 0, 6)));

        Section("Rank", Badges.All.Where(b => b.Id.StartsWith("rank.", StringComparison.Ordinal)), earned, worn);
        Section("Tournaments", Badges.All.Where(b => b.Id.StartsWith("tournament.", StringComparison.Ordinal)), earned, worn);
        foreach (var school in Palette.SchoolOrder)
            Section($"{Palette.SchoolName(school)} streaks (best so far: {Badges.BestStreak(_player, school)} in a row)", Badges.All.Where(b => b.School == school), earned, worn, school);
        Section($"Damage (biggest hit: {Badges.DamageDone(_player).ToString("N0", CultureInfo.InvariantCulture)})", Badges.All.Where(b => b.Id.StartsWith("damage.", StringComparison.Ordinal)), earned, worn);
        Section($"Healing (biggest heal: {Badges.HealingDone(_player).ToString("N0", CultureInfo.InvariantCulture)})", Badges.All.Where(b => b.Id.StartsWith("heal.", StringComparison.Ordinal)), earned, worn);
        Section("Feats", Badges.All.Where(b => b.Id.StartsWith("feat.", StringComparison.Ordinal)), earned, worn);
        Section("Boss fights", Badges.All.Where(b => b.Id.StartsWith("boss.", StringComparison.Ordinal)), earned, worn);
        Section("Roguelike", Badges.All.Where(b => b.Id.StartsWith("rogue.", StringComparison.Ordinal)), earned, worn);
        Section("Gear sets", Badges.All.Where(b => b.Id.StartsWith("gear.", StringComparison.Ordinal)), earned, worn);
        Section("Career", Badges.All.Where(b => b.Id.StartsWith("career.", StringComparison.Ordinal)), earned, worn);
        Trims();
    }

    /// <summary>Which duels count (user, 0.8.4.1, item 4).</summary>
    internal const string BadgeRulesText = "Only duels against Hard computers and against people count. Badges you earned before update 0.8.4.1 stay yours, except those for damage and healing: they go by one hit now.";

    /// <summary>What a badge's trim is, with how rare it is when it has a rarity.</summary>
    internal static string UnlocksText(PlateLook look) =>
        $"Unlocks the {look.Name.ToLowerInvariant()}{(look.Rarity is { } r ? $", {(r.StartsWith("u", StringComparison.Ordinal) ? "an" : "a")} {r} trim," : "")} for {(look.School is null ? "every school" : Palette.SchoolName(look.School))}.";

    private void Section(string heading, IEnumerable<Badge> badges, HashSet<string> earned, Badge? worn, string? school = null)
    {
        _body.Children.Add(PageParts.Text(heading, 19, school is null ? Palette.Paper : Palette.SchoolColour(school), bold: true)
            .With(t => t.Margin = new Thickness(22, 10, 0, 4)));
        var row = new WrapPanel { Margin = new Thickness(14, 0, 14, 0) };
        foreach (var badge in badges) row.Children.Add(Tile(badge, earned.Contains(badge.Id), worn?.Id == badge.Id));
        _body.Children.Add(row);
    }

    private UIElement Tile(Badge badge, bool have, bool wearing)
    {
        var all = new StackPanel();
        all.Children.Add(PageParts.Text(badge.Name, 17, have ? "#ffe7a6" : "#8fa6a0", bold: true));
        all.Children.Add(PageParts.Text(badge.How, 14, have ? Palette.Paper : "#8fa6a0").With(t => t.TextWrapping = TextWrapping.Wrap));
        if (badge.Look is { } id && Badges.FindLook(id) is { } look)
            all.Children.Add(PageParts.Text(UnlocksText(look), 13, "#cfe0d8")
                .With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); }));
        if (have)
        {
            var wear = new StartScreen.PickButton(wearing ? "Wearing" : "Wear", 70, wearing ? "Click to take it off." : "Wear this badge under your name.") { On = wearing };
            wear.Margin = new Thickness(0, 6, 0, 0);
            wear.HorizontalAlignment = HorizontalAlignment.Left;
            wear.Padding = new Thickness(10, 4, 10, 5);
            wear.Tapped += () => Wear(wearing ? null : badge.Id);
            AutomationProperties.SetAutomationId(wear, $"Wear.{badge.Id}");
            all.Children.Add(wear);
        }
        return new Border
        {
            Width = 280, MinHeight = 96, Margin = new Thickness(6), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(12),
            Background = have ? Theme.FeltDeep : Theme.Brush("#173537"), BorderThickness = new Thickness(wearing ? 2.4 : 1.2),
            BorderBrush = Theme.Brush(wearing ? Sketch.Rim : have ? "#8a7a4a" : "#2c4a4c"), Child = all,
        };
    }

    private void Trims()
    {
        _body.Children.Add(PageParts.Text("Plate trims", 19, Palette.Paper, bold: true).With(t => t.Margin = new Thickness(22, 14, 0, 2)));
        _body.Children.Add(PageParts.Text("Some badges unlock a trim for your name plate. Pick one for each school.", 15).With(t => t.Margin = new Thickness(22, 0, 0, 6)));
        foreach (var school in Palette.SchoolOrder)
        {
            var row = new WrapPanel { Margin = new Thickness(22, 2, 14, 2) };       // many trims wrap to a second line
            row.Children.Add(PageParts.Text(Palette.SchoolName(school), 16, Palette.SchoolColour(school), bold: true).With(t => { t.Width = 90; t.VerticalAlignment = VerticalAlignment.Center; }));
            var open = Badges.LooksFor(_player, school);
            string? now = Badges.WornLook(_player, school)?.Id;
            row.Children.Add(Choice("Plain", now is null, () => Trim(school, null), $"Trim.{school}.plain"));
            foreach (var look in open) row.Children.Add(Choice(look.Name, now == look.Id, () => Trim(school, look.Id), $"Trim.{school}.{look.Id}", look));
            if (open.Count == 0) row.Children.Add(PageParts.Text("No trims yet.", 14).With(t => t.VerticalAlignment = VerticalAlignment.Center));
            _body.Children.Add(row);
        }
    }

    private static UIElement Choice(string text, bool on, Action tapped, string id, PlateLook? look = null)
    {
        var pick = new StartScreen.PickButton(text, 60, null) { On = on, Padding = new Thickness(10, 4, 10, 5) };
        pick.Tapped += tapped;
        AutomationProperties.SetAutomationId(pick, id);
        if (look is null) return pick;
        var both = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0) };
        both.Children.Add(new Border
        {
            Width = 22, Height = 16, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = Theme.Brush("#f3e4c0"), BorderBrush = Theme.Brush(look.Edge), BorderThickness = new Thickness(3),
        });
        both.Children.Add(pick);
        return both;
    }
}
