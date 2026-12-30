using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The settings of the game (user, 2026-12-29), or only their Sandbox Options: the rules of the game this computer plays by. The Gl2D twin of the WPF <c>RulesPage</c>. Two tabs across the top, as the tabs of a backpack: "Rules" (how long a wizard
/// has to choose, and Fast PvP) and "Wizard stats" (sliders for the base stats of every wizard). A host's rules are the ones of the whole lobby.
/// <para>Where the toolkit has no twin of what WPF uses: the bag is shrunk to the window by a <see cref="ScaleBox"/> (WPF's <c>Viewbox</c> with <c>StretchDirection.DownOnly</c>, which also
/// maps the mouse back), a tab draws its own top-rounded shape (a <see cref="Border"/> has one radius and one thickness), and the little pictures of the tabs are drawn from the same paths as WPF's.</para>
/// <para>The Key enum of the window knows no Home and End, so a slider answers the four arrow keys only.</para>
/// </summary>
public sealed class RulesPage : ScreenPage
{
    /// <summary>The width of the bag: the same for both tabs, so nothing jumps when a tab is picked.</summary>
    private const double BagWidth = 1080;

    private GameRules rules;
    private readonly bool readOnly;
    private readonly List<(bool Pve, int Seconds, PickButton Pick)> picks = new();
    private readonly List<StatSlider> sliders = new();
    private readonly List<(bool On, PickButton Pick)> fast = new();
    private readonly List<(bool On, PickButton Pick)> report = new();
    private readonly List<(bool On, PickButton Pick)> pets = new();
    private readonly List<(bool On, PickButton Pick)> cheats = new();
    private readonly List<(bool On, PickButton Pick)> gear = new(), computerGear = new(), mana = new();
    private readonly List<(string Id, bool On, PickButton Pick)> switches = new();       // the old look's Game tab
    private readonly List<(PlaySpeed Speed, PickButton Pick)> speeds = new();
    private readonly BackpackTab rulesTab = null!, statsTab = null!;
    private readonly BackpackTab? gameTab;
    private readonly StickerBorder bag = null!;
    private readonly Element rulesBody = null!, statsBody = null!;
    private readonly Element? gameBody;
    private readonly PaperHost? paper;            // new look: the whole page
    private bool? allOpen;
    private Settings? all;                        // null = only the Sandbox options
    private int tab;                              // OptionPages.GameTab, RulesTab or StatsTab

    /// <summary>Back to where the player came from (the Back board, and Esc where nobody takes <see cref="ScreenPage.MenuWanted"/>).</summary>
    public event Action? Closed;

    /// <summary>The rules changed: a time or Fast PvP picked, a stat let go, or the stats reset. The router remembers them.</summary>
    public event Action<GameRules>? Changed;

    /// <summary>[settings] Something of the Game tab was chosen: how the settings change. The router remembers them.</summary>
    public event Action<Func<Settings, Settings>>? SettingChanged;

    /// <summary>[settings] "Unlock everything" was turned on or off: it is kept with the player.</summary>
    public event Action<bool>? AllOpenChanged;

    /// <param name="all">The settings of the game: the page has their tab too, lies over another page and goes back to it.</param>
    /// <param name="tab">The tab it opens with.</param>
    /// <param name="allOpen">Whether everything is unlocked for the player; null = nobody is signed in.</param>
    /// <param name="readOnly">A guest's look at the host's rules (0.8.4.1, item 3): every pick and slider shows what the lobby has but does nothing, and
    /// <see cref="Changed"/> never comes.</param>
    public RulesPage(GameRules rules, bool readOnly = false, Settings? all = null, int tab = OptionPages.RulesTab, bool? allOpen = null)
    {
        (this.rules, this.readOnly, this.all, this.tab) = (rules, readOnly, all, tab);
        this.allOpen = allOpen;
        EscapeLeaves = all is not null;
        if (NewLook.On)
        {
            Body.Children.Add(paper = new PaperHost());
            Lay();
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
        if (all is null) head.Children.Add(menu);
        head.Children.Add(PageParts.Heading(all is null ? "Sandbox Options" : "Settings", 28));        // gold with a shadow: WPF PageParts.Text turns a bold paper-coloured 26 or more into the title
        if (readOnly)
        {
            hostSays = PageParts.Text("The host sets these. You can look, not change.", 17, "#ffe7a6");
            hostSays.VerticalAlignment = VerticalAlignment.Center;
            hostSays.Margin = new Thickness(22, 4, 0, 0);
            head.Children.Add(hostSays);
        }
        Body.Children.Add(head);

        // The bag: a row of tabs, the chosen one joined to the panel below it.
        var bagGrid = new Grid { Width = BagWidth };
        bagGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        bagGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(30, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        rulesTab = new BackpackTab("Rules", Icons.Hourglass(), "Turn times and Fast PvP");
        statsTab = new BackpackTab("Wizard stats", Icons.Hat(), "The base stats of every wizard");
        rulesTab.Tapped += () => ShowTab(OptionPages.RulesTab);
        statsTab.Tapped += () => ShowTab(OptionPages.StatsTab);
        if (all is not null)
        {
            gameTab = new BackpackTab("Game", Icons.Hourglass(), "Sound, music and speed");
            gameTab.Tapped += () => ShowTab(OptionPages.GameTab);
            tabs.Children.Add(gameTab);
        }
        tabs.Children.Add(rulesTab);
        tabs.Children.Add(statsTab);

        bag = new StickerBorder
        {
            Padding = new Thickness(28, 20, 28, 22), CornerRadius = new CornerRadius(12),
            Background = BackpackTab.Inside, BorderBrush = GlTheme.Brush(Sketch.Rim), BorderThickness = new Thickness(3),
        };
        Grid.SetRow(bag, 1);
        bagGrid.Children.Add(bag);
        bagGrid.Children.Add(tabs);       // after the bag, so it is drawn over the bag's top line (WPF: Panel.ZIndex 1)

        // Both tabs are in the bag, the one not chosen hidden: the bag keeps one size whichever is shown. One cell as high as the highest (an Auto row); the column is the toolkit's lone star one, which
        // takes the width the bag gives it, so the words wrap at the bag's edge (an Auto column would be as wide as the longest unwrapped line).
        rulesBody = RulesBody();
        statsBody = StatsBody();
        var both = new Grid();
        both.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        both.Children.Add(rulesBody);
        both.Children.Add(statsBody);
        if (all is not null) both.Children.Add(gameBody = GameBody());
        bag.Child = both;

        fit = new ScaleBox((nat, room) =>
        {
            if (nat.Width <= 0 || nat.Height <= 0) return 1;
            double kw = double.IsInfinity(room.Width) ? 1 : room.Width / nat.Width, kh = double.IsInfinity(room.Height) ? 1 : room.Height / nat.Height;
            return Math.Clamp(Math.Min(kw, kh), 0.1, 1);
        })
        {
            Child = bagGrid, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 12, 20, 16),
        };
        Grid.SetRow(fit, 1);
        Body.Children.Add(fit);
        Refresh();
        ShowTab(tab);
    }

    private readonly ScaleBox fit = null!;

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get => paper?.Buttons["Back"] ?? backButton; private init => backButton = value; }
    private readonly ActionButton backButton = null!;

    /// <summary>[new look] The boards of the page by the ids of the WPF page.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards => paper!.Buttons;

    /// <summary>The line "The host sets these..." of a read-only page; null when the page can be changed.</summary>
    internal string? HostSays => paper is not null ? paper.Said.FirstOrDefault(s => s.StartsWith("The host sets these", StringComparison.Ordinal)) : hostSays?.Text;
    private readonly TextBlock? hostSays;

    /// <summary>A guest's look at the host's rules: nothing on it changes anything.</summary>
    internal bool IsReadOnly => readOnly;

    /// <summary>The Reset all board of the wizard stats.</summary>
    public ActionButton ResetButton { get; private set; } = null!;

    internal GameRules Rules => rules;

    /// <summary>True while the wizard stats are shown.</summary>
    internal bool ShowingStats => tab == OptionPages.StatsTab;
    /// <summary>The tab that is open.</summary>
    internal int ShownTab => tab;
    /// <summary>[settings] The board of a speed, and of a switch: "AddWon", "EquipGear" or "KeepCopy".</summary>
    internal Element SpeedPick(PlaySpeed speed) => paper?.Buttons[$"SettingsSpeed_{speed}"] ?? (Element)speeds.Single(s => s.Speed == speed).Pick;
    internal Element SwitchPick(string id, bool on) => paper?.Buttons[$"Settings{id}_{(on ? "On" : "Off")}"] ?? (Element)switches.Single(s => s.Id == id && s.On == on).Pick;

    /// <summary>The two tabs of the bag.</summary>
    internal Element RulesTab => paper?.Buttons["RulesTab"] ?? (Element)rulesTab;
    internal Element StatsTab => paper?.Buttons["StatsTab"] ?? (Element)statsTab;

    /// <summary>The bag, and the scale it is shown at (1 unless the window is too small for it).</summary>
    internal StickerBorder Bag => bag;
    internal double BagScale => fit.Scale;

    /// <summary>The slider of one stat (its id in <see cref="WizardStats.Sliders"/>).</summary>
    internal StatSlider SliderFor(string id) => sliders.Single(s => s.Stat.Id == id);

    /// <summary>The choice of seconds in a row (PvE or PvP).</summary>
    internal Element SecondsPick(bool pve, int seconds) => paper?.Buttons[$"{(pve ? "PvE" : "PvP")}Seconds{seconds}"] ?? (Element)picks.Single(p => p.Pve == pve && p.Seconds == seconds).Pick;

    /// <summary>The On or Off board of Fast PvP.</summary>
    internal Element FastPick(bool on) => paper?.Buttons["FastPvP" + (on ? "On" : "Off")] ?? (Element)fast.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the battle report (0.8.4.1, item 10a).</summary>
    internal Element ReportPick(bool on) => paper?.Buttons["BattleReport" + (on ? "On" : "Off")] ?? (Element)report.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the pet places (0.8.4.1, item 8a).</summary>
    internal Element PetPick(bool on) => paper?.Buttons["PetPlaces" + (on ? "On" : "Off")] ?? (Element)pets.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of "Gear" and of "Gear for computer wizards" (task 6.4).</summary>
    internal Element GearPick(bool on) => paper?.Buttons["Gear" + (on ? "On" : "Off")] ?? (Element)gear.Single(f => f.On == on).Pick;
    internal Element ComputerGearPick(bool on) => paper?.Buttons["ComputerGear" + (on ? "On" : "Off")] ?? (Element)computerGear.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the mana of the Roguelike (user 2026-12-22).</summary>
    internal Element ManaPick(bool on) => paper?.Buttons["RunMana" + (on ? "On" : "Off")] ?? (Element)mana.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the boss cheats (task 5.5).</summary>
    internal Element CheatsPick(bool on) => paper?.Buttons["BossCheats" + (on ? "On" : "Off")] ?? (Element)cheats.Single(f => f.On == on).Pick;

    protected override void Leave() => Closed?.Invoke();

    internal void ShowTab(bool stats) => ShowTab(stats ? OptionPages.StatsTab : OptionPages.RulesTab);

    internal void ShowTab(int open)
    {
        tab = open;
        if (paper is not null)
        {
            Lay();
            return;
        }
        (rulesTab.On, statsTab.On) = (tab == OptionPages.RulesTab, tab == OptionPages.StatsTab);
        rulesBody.Visibility = rulesTab.On ? Visibility.Visible : Visibility.Hidden;
        statsBody.Visibility = statsTab.On ? Visibility.Visible : Visibility.Hidden;
        if (gameTab is null) return;
        gameTab.On = tab == OptionPages.GameTab;
        gameBody!.Visibility = gameTab.On ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>The settings changed on a page over this one, or in the duel below it.</summary>
    internal override void Heard(Settings now)
    {
        if (all is not null) all = now;
        if (!readOnly) rules = now.Rules;
        if (paper is not null) { Lay(); return; }
        Refresh();
        foreach (var s in sliders) s.Show(s.Stat.Get(rules.Stats));
    }

    private void Choose(Func<Settings, Settings> change)
    {
        all = change(all!);
        if (paper is not null) Lay(); else Refresh();
        SettingChanged?.Invoke(change);
    }

    private void ChooseAllOpen(bool on)
    {
        allOpen = on;
        if (paper is not null) Lay(); else Refresh();
        AllOpenChanged?.Invoke(on);
    }

    private void ChooseSpeed(PlaySpeed speed) => Choose(s => s with { Speed = speed });
    private void ChooseAddWon(bool on) => Choose(s => s with { AddWonCardsToDeck = on, LastCardPlace = null });
    private void ChooseEquip(bool on) => Choose(s => s with { EquipNewGear = on });
    private void ChooseKeepCopy(bool on) => Choose(s => s with { KeepRunSaveCopyAtEveryRewardPick = on });
    private static void PutSounds(Paper p, double x, double y, double w, double h)
    {
        p.Put(new SoundButton { FontSize = 26 }, x, y, w, h);
        p.Put(new SoundButton(music: true) { FontSize = 26 }, x + w + 20, y, w, h);
    }

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="OptionPages"/>, for both versions.</summary>
    private void Lay()
    {
        sliders.Clear();
        foreach (var stat in WizardStats.Sliders) sliders.Add(SliderOf(stat));
        void Back() => Closed?.Invoke();
        paper!.Show(p =>
        {
            if (tab == OptionPages.StatsTab) OptionPages.Stats(p, sliders, readOnly ? null : ResetStats, Back, ShowTab, all is not null);
            else if (tab == OptionPages.RulesTab || all is not { } s) OptionPages.Rules(p, rules, readOnly ? null : Set, Back, ShowTab, all is not null);
            else OptionPages.Game(p, new SettingRows("Settings")
            {
                SoundButtons = PutSounds, Speed = s.Speed, ChooseSpeed = ChooseSpeed, AddWon = s.AddWonCardsToDeck, ChooseAddWon = ChooseAddWon, Equip = s.EquipNewGear, ChooseEquip = ChooseEquip,
                KeepCopy = s.KeepRunSaveCopyAtEveryRewardPick, ChooseKeepCopy = ChooseKeepCopy,
                AllOpen = allOpen == true, ChooseAllOpen = allOpen is null ? null : ChooseAllOpen,
            }, Back, ShowTab);
        });
        paper.Buttons["RulesTab"].ToolTip = "Turn times and Fast PvP";
        paper.Buttons["StatsTab"].ToolTip = "The base stats of every wizard";
        if (paper.Buttons.TryGetValue("ResetStats", out var reset)) ResetButton = reset;
    }

    private void Set(GameRules changed)
    {
        rules = changed;
        Lay();
        Changed?.Invoke(rules);
    }

    private StatSlider SliderOf(WizardStats.Slider stat)
    {
        var slider = new StatSlider(stat, stat.Get(rules.Stats)) { ReadOnly = readOnly };
        slider.Moved += v => rules = rules with { Stats = stat.Set(rules.Stats, v) };
        slider.LetGo += () => Changed?.Invoke(rules);
        return slider;
    }

    /// <summary>[old look, settings] Sound, speed and the switches of a run.</summary>
    private Element GameBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Sound and music", 20, Sketch.Heading, bold: true, bottom: 10));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16), Children = { new SoundButton { FontSize = 26 }, new SoundButton(music: true) { FontSize = 26 } } });
        body.Children.Add(PageParts.Text("Speed of a fight", 20, Sketch.Heading, bold: true, bottom: 10));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        foreach (var speed in Enum.GetValues<PlaySpeed>())
        {
            var pick = new PickButton(speed.ToString(), 110, null);
            pick.Tapped += () => ChooseSpeed(speed);
            speeds.Add((speed, pick));
            row.Children.Add(pick);
        }
        body.Children.Add(row);
        Switch("AddWon", "Add won cards to my deck", "In the Roguelike, a card you win or buy goes into your deck when it has room, and always into your collection. Off: only into your collection.", ChooseAddWon);
        Switch("EquipGear", "Put on new gear", "A piece you win or buy goes on when you can wear it and its place is empty, or it is of the same level or higher. Off: every piece goes to your bag.", ChooseEquip);
        Switch("KeepCopy", "Keep a copy of every save", "In the Roguelike, the game writes a copy each time you pick a reward, in run-copies beside your saved run. It keeps the newest 20.", ChooseKeepCopy);
        if (allOpen is not null) Switch("AllOpen", "Unlock everything", SettingRows.AllOpenWords, ChooseAllOpen);
        return body;

        void Switch(string id, string name, string words, Action<bool> choose)
        {
            body.Children.Add(PageParts.Text(name, 20, Sketch.Heading, bold: true, bottom: 6));
            body.Children.Add(PageParts.Text(words, 16, bottom: 8));
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            foreach (bool on in new[] { true, false })
            {
                var pick = new PickButton(on ? "On" : "Off", 110, null);
                pick.Tapped += () => choose(on);
                switches.Add((id, on, pick));
                line.Children.Add(pick);
            }
            body.Children.Add(line);
        }
    }

    private Element RulesBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Time to choose", 20, Sketch.Heading, bold: true, bottom: 10));
        body.Children.Add(PageParts.Text("When the time is up, the wizard passes. When you host, your rules count for everybody.", 16, bottom: 10));
        body.Children.Add(Row(true, "In PvE"));
        body.Children.Add(Row(false, "In PvP"));

        // The switches stand two beside each other (task 6.4): one under the other the page would shrink too much to read on a small window.
        var switches = new Grid();
        foreach (double share in new[] { 1.0, 1.0 }) switches.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        var cells = Enumerable.Range(0, 7).Select(i =>
        {
            if (i % 2 == 0) switches.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel { Margin = new Thickness(i % 2 * 14, 0, (1 - i % 2) * 14, 0) };
            Grid.SetRow(cell, i / 2);
            Grid.SetColumn(cell, i % 2);
            switches.Children.Add(cell);
            return cell;
        }).ToArray();
        body.Children.Add(switches);

        var fastHead = PageParts.Text("Fast PvP", 20, Sketch.Heading, bold: true, bottom: 6);
        fastHead.Margin = new Thickness(0, 18, 0, 6);
        cells[0].Children.Add(fastHead);
        cells[0].Children.Add(PageParts.Text("In duels against people, every attack has 20% more pierce, and damage grows by 10% each round, " +
            "up to 200%. Healing stays as it is.", 16, bottom: 10));
        var fastRow = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Duels against people are Fast PvP." : "Ordinary duels.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = rules with { FastPvP = o };
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            fast.Add((o, pick));
            fastRow.Children.Add(pick);
        }
        cells[0].Children.Add(fastRow);

        var reportHead = PageParts.Text("Battle report", 20, Sketch.Heading, bold: true, bottom: 6);
        reportHead.Margin = new Thickness(0, 18, 0, 6);
        cells[1].Children.Add(reportHead);
        cells[1].Children.Add(PageParts.Text("After a duel, show what each wizard did: damage, healing, the biggest hit, who was knocked out, " +
            "and who did the most.", 16, bottom: 10));
        var reportRow = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Show the report after a duel." : "No report after a duel.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = rules with { ShowBattleReport = o };
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            report.Add((o, pick));
            reportRow.Children.Add(pick);
        }
        cells[1].Children.Add(reportRow);

        var petHead = PageParts.Text("Minion places", 20, Sketch.Heading, bold: true, bottom: 6);
        petHead.Margin = new Thickness(0, 18, 0, 6);
        cells[2].Children.Add(petHead);
        cells[2].Children.Add(PageParts.Text("With this on, a minion stands just behind its wizard on a place of its own, so full sides (4 against 4, 8 against 8) can have minions too. " +
            "A Myth wizard has it beside its three on the free places.", 16, bottom: 10));
        var petRow = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "A minion stands just behind its wizard, on a place of its own." : "Minions only on the free places.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = rules with { PetPlaces = o };
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            pets.Add((o, pick));
            petRow.Children.Add(pick);
        }
        cells[2].Children.Add(petRow);

        var cheatHead = PageParts.Text("Boss cheats", 20, Sketch.Heading, bold: true, bottom: 6);
        cheatHead.Margin = new Thickness(0, 18, 0, 6);
        cells[3].Children.Add(cheatHead);
        cells[3].Children.Add(PageParts.Text("Bosses cheat: they answer what you do out of turn and for nothing. With this off no boss cheats, in boss fights and in the Roguelike, but that fight or run earns no badge. A run keeps what it started with.", 16, bottom: 10));
        var cheatRow = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Bosses cheat." : "No boss cheats, and no badge for that fight or run.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = rules with { BossCheats = o };
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            cheats.Add((o, pick));
            cheatRow.Children.Add(pick);
        }
        cells[3].Children.Add(cheatRow);

        AddSwitch(cells[4], "Gear", "You wear the gear of your gearset in duels, boss fights and tournaments. With this off nobody wears any, computer wizards included. The Roguelike keeps its own gear.",
            gear, "People wear their gearsets.", "Nobody wears gear.", (r, on) => r with { Gear = on });
        AddSwitch(cells[5], "Gear for computer wizards", "Computer wizards wear gear too: a drawn set for the level of the duel, never of a higher level than the best piece you have found. The bosses keep what they have.",
            computerGear, "Computer wizards wear gear too.", "Computer wizards wear no gear.", (r, on) => r with { ComputerGear = on });
        AddSwitch(cells[6], "Mana in the Roguelike", "You start with full mana in the Roguelike and every spell takes some of it. With this off spells cost no mana there, but that run earns no badge. A run keeps what it started with.",
            mana, "Spells cost mana in the Roguelike.", "Spells cost no mana in the Roguelike, and no badge for that run.", (r, on) => r with { RunMana = on });
        return body;
    }

    /// <summary>A heading, what it does, and an Off and an On board (task 6.4).</summary>
    private void AddSwitch(Panel body, string heading, string words, List<(bool On, PickButton Pick)> picks, string tipOn, string tipOff, Func<GameRules, bool, GameRules> set)
    {
        var head = PageParts.Text(heading, 20, Sketch.Heading, bold: true, bottom: 6);
        head.Margin = new Thickness(0, 18, 0, 6);
        body.Children.Add(head);
        body.Children.Add(PageParts.Text(words, 16, bottom: 10));
        var row = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? tipOn : tipOff) { Margin = new Thickness(0, 0, 6, 6) };
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = set(rules, o);
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            picks.Add((o, pick));
            row.Children.Add(pick);
        }
        body.Children.Add(row);
    }

    private Element StatsBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Wizard stats", 20, Sketch.Heading, bold: true, bottom: 6));
        body.Children.Add(PageParts.Text("These count for every wizard, computer wizards too. Bosses and minions keep their own. " +
            "When you host, your stats count for everybody.", 16, bottom: 12));

        var columns = new Grid();
        columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));        // a grid with only a star row has no height of its own in the toolkit
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(40)));
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        var right = new StackPanel();
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);
        int half = (WizardStats.Sliders.Count + 1) / 2;
        for (int i = 0; i < WizardStats.Sliders.Count; i++)
        {
            var stat = WizardStats.Sliders[i];
            var slider = new StatSlider(stat, stat.Get(rules.Stats)) { Margin = new Thickness(0, 5, 0, 5), ReadOnly = readOnly };
            slider.Moved += v => rules = rules with { Stats = stat.Set(rules.Stats, v) };
            slider.LetGo += () => Changed?.Invoke(rules);
            sliders.Add(slider);
            (i < half ? left : right).Children.Add(slider);
        }
        body.Children.Add(columns);

        ResetButton = PageParts.Button("Reset all", ResetStats);
        ResetButton.HorizontalAlignment = HorizontalAlignment.Left;
        ResetButton.Margin = new Thickness(0, 14, 0, 0);
        if (readOnly) ResetButton.Visibility = Visibility.Collapsed;
        body.Children.Add(ResetButton);
        return body;
    }

    /// <summary>Every stat back to where it starts.</summary>
    internal void ResetStats()
    {
        if (readOnly) return;
        rules = rules with { Stats = new WizardStats() };
        foreach (var s in sliders) s.Show(s.Stat.Default);
        Changed?.Invoke(rules);
    }

    private Element Row(bool pve, string label)
    {
        var row = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        row.Children.Add(PageParts.Text(label, 17, Palette.Paper, bold: true, bottom: 4));
        var line = new WrapPanel();
        foreach (int seconds in GameRules.TurnChoices)
        {
            int s = seconds;
            var pick = new PickButton(s == 0 ? "No limit" : $"{s} s", minWidth: 58,
                tip: s == 0 ? "Take as long as you like." : $"{s} seconds to choose a card.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (readOnly) return;
                rules = pve ? rules with { PvESeconds = s } : rules with { PvPSeconds = s };
                Refresh();
                Changed?.Invoke(rules);
            };
            if (readOnly) Lock(pick);
            picks.Add((pve, s, pick));
            line.Children.Add(pick);
        }
        row.Children.Add(line);
        return row;
    }

    /// <summary>A pick that shows the host's choice but can not be clicked.</summary>
    private static void Lock(PickButton pick)
    {
        pick.IsHitTestVisible = false;
        pick.Focusable = false;
    }

    private void Refresh()
    {
        foreach (var (speed, pick) in speeds) pick.On = speed == all!.Speed;
        foreach (var (id, on, pick) in switches) pick.On = on == (id switch { "AddWon" => all!.AddWonCardsToDeck, "EquipGear" => all!.EquipNewGear, "AllOpen" => allOpen == true, _ => all!.KeepRunSaveCopyAtEveryRewardPick });
        foreach (var (pve, seconds, pick) in picks) pick.On = seconds == (pve ? rules.PvESeconds : rules.PvPSeconds);
        foreach (var (on, pick) in fast) pick.On = on == rules.FastPvP;
        foreach (var (on, pick) in report) pick.On = on == rules.ShowBattleReport;
        foreach (var (on, pick) in pets) pick.On = on == rules.PetPlaces;
        foreach (var (on, pick) in cheats) pick.On = on == rules.BossCheats;
        foreach (var (on, pick) in gear) pick.On = on == rules.Gear;
        foreach (var (on, pick) in computerGear) pick.On = on == rules.ComputerGear;
        foreach (var (on, pick) in mana) pick.On = on == rules.RunMana;
    }

    /// <summary>A tab of the bag: a picture and a word. The chosen one is the colour of the panel and joins it; the others are dark wood.</summary>
    internal sealed class BackpackTab : Tappable
    {
        /// <summary>The inside of the bag, and of the chosen tab.</summary>
        public static readonly SolidColorBrush Inside = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9);

        private const double Radius = 12, PictureSize = 34, Gap = 3, WordSize = 16 * PageParts.TextScale;
        private static readonly SolidColorBrush Shadow = GlTheme.Brush(Sketch.LetterEdge);
        private readonly string word;
        private readonly Element picture;
        private bool on;

        public BackpackTab(string word, Element icon, string tip)
        {
            this.word = word;
            picture = icon;
            Sticker = false;
            CornerRadius = new CornerRadius(Radius, Radius, 0, 0);
            Width = 168;
            VerticalAlignment = VerticalAlignment.Bottom;
            Background = Inside;       // so it takes the mouse (a border without a fill does not)
            ToolTip = tip;
            Restyle();
        }

        /// <summary>The name on the tab.</summary>
        public string Word => word;

        public bool On
        {
            get => on;
            set { on = value; Restyle(); OwnerHost?.InvalidateLayout(); }
        }

        private void Restyle()
        {
            if (NewLook.On)
            {
                Width = PageLook.TabFace + 34 + Lettering.Of(word, 17).Width;
                (Height, BorderThickness, Padding) = (on ? 56 : 50, new Thickness(0), new Thickness(0));
                Margin = new Thickness(0, 0, 4, on ? -3 : 0);
                return;
            }
            if (on)
            {
                // Taller, the colour of the bag, and over the bag's top line, so it is one piece with it.
                BorderThickness = new Thickness(3, 3, 3, 0);
                Height = 80;
                Margin = new Thickness(0, 0, 8, -7);
                Padding = new Thickness(10, 6, 10, 10);
            }
            else
            {
                BorderThickness = new Thickness(2.4, 2.4, 2.4, 0);
                Height = 68;
                Margin = new Thickness(0, 0, 8, 2);
                Padding = new Thickness(10, 5, 10, 4);
            }
        }

        /// <summary>The tab of the new look: a sheet of paper that joins the page, the others the boards of buttons.</summary>
        private void DrawTab(DrawingContext dc, Rect b)
        {
            var board = new LookBoard(dc, b);
            DuelLook.Tab(board, b.Width, b.Height, PageLook.TabColour(word), on, IsMouseOver);
            board.Words(word, PageLook.TabFace + 12, (b.Height - 17) / 2 + 1, 17, DuelLook.OnTab(on, IsMouseOver), 0);
        }

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            if (b.Width < 10 || b.Height < 10) return;
            Brush fill;
            SolidColorBrush rim, letters;
            if (on) (fill, rim, letters) = (Inside, GlTheme.Brush(Sketch.Rim), GlTheme.Brush(Sketch.Heading));
            else (fill, rim, letters) = Sketch.Board(false, IsMouseOver);
            double t = BorderThickness.Top;
            if (NewLook.On) { DrawTab(dc, b); return; }

            // Rounded at the top only: a rounded box taller than the tab, cut off at the tab's foot, so it has no bottom edge and no bottom line.
            dc.PushClip(b);
            var tall = new Rect(b.X, b.Y, b.Width, b.Height + Radius * 2);
            dc.DrawRoundedRectangle(fill, null, tall, Radius, Radius);
            dc.DrawRoundedRectangle(null, new Pen(rim, t), new Rect(tall.X + t / 2, tall.Y + t / 2, tall.Width - t, tall.Height - t), Radius - t / 2, Radius - t / 2);
            dc.Pop();

            var atlas = dc.Fonts.Atlas(true, WordSize);
            double lineH = atlas.LineHeight, wordW = atlas.Measure(word, kern: true).Width;
            double top = b.Y + t + Padding.Top, room = b.Height - t - Padding.Top - Padding.Bottom;
            double y = top + (room - (PictureSize + Gap + lineH)) / 2;
            picture.Measure(new Size(PictureSize, PictureSize));
            picture.Arrange(new Rect(b.X + (b.Width - PictureSize) / 2, y, PictureSize, PictureSize));
            picture.OnRender(dc);

            double wx = b.X + (b.Width - wordW) / 2, wy = y + PictureSize + Gap;
            dc.DrawText(word, true, WordSize, Shadow, new Point(wx + 0.55, wy + 1.5));       // the hard shadow of OnBoard: direction 290, depth 1.6
            dc.DrawText(word, true, WordSize, letters, new Point(wx, wy));
        }
    }

    /// <summary>The little pictures of the tabs: a few filled paths with a pen line, drawn in a 28 by 28 box and scaled to the room (the WPF canvas of paths in a Viewbox).</summary>
    private static class Icons
    {
        private static readonly Pen Line = new(Sketch.PenBrush, 1.3, LineCap.Flat, LineJoin.Round);

        public static Element Hourglass() => new Picture(
            Part("M 6,4 H 22 C 22,10 16,12 15,14 C 16,16 22,18 22,24 H 6 C 6,18 12,16 13,14 C 12,12 6,10 6,4 Z", "#d6ecf2", true),
            Part("M 9.5,8 H 18.5 C 17.5,10.5 15,12 14,13.4 C 13,12 10.5,10.5 9.5,8 Z M 8,24 C 9,20.5 12.5,19.4 14,18.2 C 15.5,19.4 19,20.5 20,24 Z", "#e8b44a", false),
            Part("M 3,1.5 H 25 V 4.5 H 3 Z M 3,23.5 H 25 V 26.5 H 3 Z", "#8a5424", true));

        public static Element Hat() => new Picture(
            Part("M 7,22 C 9,15 11,8 15,2 C 16,6 18.5,8 22,9 C 19.5,11 19,16 21,22 Z", "#5b3a96", true),
            Part("M 1.5,23 C 6,19.6 22,19.6 26.5,23 C 22,26.4 6,26.4 1.5,23 Z", "#4a2f7a", true),
            Part("M 7.4,19.6 C 11,18.4 17,18.4 20.6,19.6 L 20.9,21.4 C 17,20.4 11,20.4 7.1,21.4 Z", "#d9b558", true),
            Part("M 13.5,10 L 14.6,12.3 L 17,12.6 L 15.2,14.2 L 15.7,16.6 L 13.5,15.4 L 11.3,16.6 L 11.8,14.2 L 10,12.6 L 12.4,12.3 Z", Sketch.Heading, true));

        private static (Geometry Shape, SolidColorBrush Fill, bool Stroke) Part(string data, string fill, bool stroke) => (GlTheme.ParseGeometry(data), GlTheme.Brush(fill), stroke);

        private sealed class Picture : Element
        {
            private readonly (Geometry Shape, SolidColorBrush Fill, bool Stroke)[] parts;

            public Picture(params (Geometry, SolidColorBrush, bool)[] parts)
            {
                this.parts = parts;
                IsHitTestVisible = false;
            }

            public override void OnRender(DrawingContext dc)
            {
                var b = RenderBounds;
                double k = Math.Min(b.Width, b.Height) / 28.0;
                dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)b.X, (float)b.Y)));
                foreach (var (shape, fill, stroke) in parts) dc.DrawGeometry(fill, stroke ? Line : null, shape);
                dc.Pop();
            }
        }
    }
}

/// <summary>One stat as a slider: its name and what it does, a dark track with a gold knob, and the value. Drag it, click the track, or use
/// the arrow keys (the window's keys have no Home and End, so those two ends are not wired). The Gl2D twin of the WPF <c>StatSlider</c>.</summary>
internal sealed class StatSlider : Border
{
    private readonly Track track;
    private readonly TextBlock value;

    /// <summary>While it moves: the new value.</summary>
    public event Action<int>? Moved;
    /// <summary>When it is let go: the time to keep it.</summary>
    public event Action? LetGo;

    public StatSlider(WizardStats.Slider stat, int value)
    {
        Stat = stat;
        Value = Snap(value);
        Focusable = true;
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));        // so the whole row takes the mouse (to focus it)
        ToolTip = $"{stat.Label}: {stat.Help} From {Words(stat, stat.Min)} to {Words(stat, stat.Max)}.";
        if (NewLook.On)
        {
            // The whole row is painted (OptionPages.Stat); the line lies on it.
            this.value = new TextBlock { Text = Words(stat, Value) };
            Child = track = new Track(this) { Width = OptionPages.LineLong + 2 * OptionPages.Beside, Margin = new Thickness(OptionPages.LineAt - OptionPages.Beside, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            return;
        }

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(190)));
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(70)));

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text(stat.Label, 17, Palette.Paper, bold: true));
        words.Children.Add(PageParts.Text(stat.Help, 13));
        grid.Children.Add(words);

        track = new Track(this) { Height = 30, Margin = new Thickness(10, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(track, 1);
        grid.Children.Add(track);

        this.value = PageParts.Text("", 18, Sketch.Heading, bold: true);
        this.value.TextWrapping = TextWrapping.NoWrap;
        this.value.HorizontalAlignment = HorizontalAlignment.Right;
        this.value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(this.value, 2);
        grid.Children.Add(this.value);
        this.value.Text = Words(stat, Value);
        Child = grid;
    }

    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (NewLook.On) OptionPages.Stat(new LookBoard(dc, RenderBounds), Stat, Value, Shown, IsFocused);
    }

    public WizardStats.Slider Stat { get; }
    public int Value { get; private set; }

    /// <summary>A guest's look at the host's value: it can not be moved by mouse, keys or <see cref="Move"/>.</summary>
    public bool ReadOnly
    {
        get => readOnly;
        init
        {
            readOnly = value;
            Focusable = !value;
            IsHitTestVisible = !value;
        }
    }
    private readonly bool readOnly;

    /// <summary>What the value says: "120%", "+10%", "3".</summary>
    internal string Shown => value.Text;

    /// <summary>The track the knob runs on (a test drags it).</summary>
    internal Element TrackElement => track;

    internal static string Words(WizardStats.Slider stat, int v) =>
        stat.Unit == "" ? v.ToString() : stat.Min < 0 && v > 0 ? $"+{v}{stat.Unit}" : $"{v}{stat.Unit}";

    private int Snap(int v) => Math.Clamp(Stat.Min + (int)Math.Round((v - Stat.Min) / (double)Stat.Step, MidpointRounding.AwayFromZero) * Stat.Step, Stat.Min, Stat.Max);

    /// <summary>To a value as the player moves it (snapped to a step, kept in range).</summary>
    internal void Move(int v)
    {
        if (readOnly) return;
        v = Snap(v);
        if (v == Value) return;
        Show(v);
        Moved?.Invoke(v);
    }

    /// <summary>A step or more to one side, as an arrow key does.</summary>
    internal void Nudge(int steps)
    {
        if (readOnly) return;
        Move(Value + steps * Stat.Step);
        LetGo?.Invoke();
    }

    /// <summary>Shows a value without telling anyone.</summary>
    internal void Show(int v)
    {
        Value = Snap(v);
        PageParts.Say(value, Words(Stat, Value));
    }

    private double Fraction(int v) => (v - Stat.Min) / (double)(Stat.Max - Stat.Min);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button == MouseButton.Left) Focus();
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        int? to = e.Key switch
        {
            Key.Left or Key.Down => Value - Stat.Step,
            Key.Right or Key.Up => Value + Stat.Step,
            _ => null,
        };
        if (to is not { } v || readOnly) return;
        Move(v);
        LetGo?.Invoke();
        e.Handled = true;
    }

    private sealed class Track : Element
    {
        private const double Knob = 9.5;
        private static readonly SolidColorBrush Groove = GlTheme.Brush("#1a0d06"), Filled = GlTheme.Brush(Sketch.Rim), Mark = GlTheme.Brush(Sketch.Parchment);
        private static readonly Pen GroovePen = new(GlTheme.Brush(Sketch.RimDull), 1.4), KnobPen = new(Sketch.PenBrush, 1.8);
        private static readonly Brush KnobFill = MakeKnobFill();
        private readonly StatSlider owner;
        private bool dragging;

        public Track(StatSlider owner) => this.owner = owner;

        private static Brush MakeKnobFill()
        {
            var g = new RadialGradientBrush { GradientOrigin = new Point(0.35, 0.3) };
            g.GradientStops.Add(new GradientStop(Color.Parse("#fff0b0"), 0));
            g.GradientStops.Add(new GradientStop(Color.Parse("#c99a2e"), 1));
            return g;
        }

        private static double Left => NewLook.On ? OptionPages.Beside : Knob + 1;
        private double Right => Math.Max(Left + 1, RenderBounds.Width - Left);
        private double X(int v) => Left + (Right - Left) * owner.Fraction(v);

        public override void OnRender(DrawingContext dc)
        {
            if (NewLook.On) return;
            var b = RenderBounds;
            double y = b.Y + b.Height / 2;
            dc.DrawRoundedRectangle(Groove, GroovePen, new Rect(b.X + Left - 4, y - 4.5, Right - Left + 8, 9), 4.5, 4.5);
            double from = X(Math.Clamp(0, owner.Stat.Min, owner.Stat.Max)), to = X(owner.Value);
            if (Math.Abs(to - from) > 0.5)
                dc.DrawRoundedRectangle(Filled, null, new Rect(b.X + Math.Min(from, to), y - 3, Math.Abs(to - from), 6), 3, 3);
            double d = X(owner.Stat.Default);                    // where it starts, a little mark
            dc.DrawRectangle(Mark, null, new Rect(b.X + d - 1, y + 7, 2, 6));
            dc.DrawEllipse(KnobFill, KnobPen, new Point(b.X + to, y), Knob, Knob);
        }

        /// <summary>A mouse place of the screen as a place on the track: the bag may be drawn smaller than it was laid out (the <see cref="ScaleBox"/> maps the mouse for hit testing, not for the places it reports).</summary>
        private double LocalX(double screenX)
        {
            Element inside = this;
            for (var p = Parent; p is not null; inside = p, p = p.Parent)
                if (p is PartScale paper) return inside.RenderBounds.X + (screenX - inside.RenderBounds.X) / paper.Factor;
                else if (p is ScaleBox { Child: { } child } box)
                {
                    double ox = child.RenderBounds.X;
                    return ox + (screenX - ox) / box.Scale;
                }
            return screenX;
        }

        private void MoveTo(double screenX)
        {
            var s = owner.Stat;
            double f = Math.Clamp((LocalX(screenX) - RenderBounds.X - Left) / (Right - Left), 0, 1);
            owner.Move((int)Math.Round(s.Min + f * (s.Max - s.Min)));
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            owner.Focus();
            dragging = true;                 // the host keeps the mouse with this element until the button is let go
            MoveTo(e.Position.X);
            e.Handled = true;
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            MoveTo(e.Position.X);
            e.Handled = true;
        }

        public override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!dragging || e.Button != MouseButton.Left) return;
            dragging = false;
            owner.LetGo?.Invoke();
            e.Handled = true;
        }
    }
}
