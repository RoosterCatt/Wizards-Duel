using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The settings of the game (user, 2026-12-29), or only their Sandbox Options: the rules of the game this computer plays by. Two tabs across the top, as the tabs of a backpack
/// (user, 2026-12-05 night: "make this option a separate tab than the rules, but under the same button, look at how w101 does their
/// backpack tabs"): "Rules" (how long a wizard has to choose) and "Wizard stats" (sliders for the base stats of every wizard).
/// A host's rules are the ones of the whole lobby: the host edits them from the lobby, a guest looks at them read-only (0.8.4.1, item 3).</summary>
internal sealed class RulesPage : Grid, IHearsSettings
{
    /// <summary>The width of the bag: the same for both tabs, so nothing jumps when a tab is picked.</summary>
    private const double BagWidth = 1080;

    private GameRules _rules;
    private readonly bool _readOnly;
    private readonly List<(bool Pve, int Seconds, StartScreen.PickButton Pick)> _picks = new();
    private readonly List<StatSlider> _sliders = new();
    private readonly List<(bool On, StartScreen.PickButton Pick)> _fast = new();
    private readonly List<(bool On, StartScreen.PickButton Pick)> _report = new();
    private readonly List<(bool On, StartScreen.PickButton Pick)> _pets = new();
    private readonly List<(bool On, StartScreen.PickButton Pick)> _cheats = new(), _mana = new();

    private readonly List<(bool On, StartScreen.PickButton Pick)> _gear = new(), _computerGear = new();

    /// <summary>The On or Off board of "Gear" and of "Gear for computer wizards" (task 6.4).</summary>
    internal FrameworkElement GearPick(bool on) => _paper?.Find("Gear" + (on ? "On" : "Off")) ?? _gear.Single(f => f.On == on).Pick;
    internal FrameworkElement ComputerGearPick(bool on) => _paper?.Find("ComputerGear" + (on ? "On" : "Off")) ?? _computerGear.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the mana of the Roguelike (user 2026-12-22).</summary>
    internal FrameworkElement ManaPick(bool on) => _paper?.Find("RunMana" + (on ? "On" : "Off")) ?? _mana.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the boss cheats (task 5.5).</summary>
    internal FrameworkElement CheatsPick(bool on) => _paper?.Find("BossCheats" + (on ? "On" : "Off")) ?? _cheats.Single(f => f.On == on).Pick;

    /// <summary>The On or Off board of the pet places (0.8.4.1, item 8a).</summary>
    internal FrameworkElement PetPick(bool on) => _paper?.Find("PetPlaces" + (on ? "On" : "Off")) ?? _pets.Single(f => f.On == on).Pick;
    private readonly List<(string Id, bool On, StartScreen.PickButton Pick)> _switches = new();       // the old look's Game tab
    private readonly List<(PlaySpeed Speed, StartScreen.PickButton Pick)> _speeds = new();
    private readonly BackpackTab _rulesTab = null!, _statsTab = null!;
    private readonly BackpackTab? _gameTab;
    private readonly StickerBorder _bag = null!;
    private readonly FrameworkElement _rulesBody = null!, _statsBody = null!;
    private readonly FrameworkElement? _gameBody;

    private readonly PaperHost? _paper;            // new look: the whole page
    private bool? _allOpen;
    private Settings? _all;                         // null = only the Sandbox options
    private int _tab;                               // OptionPages.GameTab, RulesTab or StatsTab

    public event Action? Closed;
    public event Action<GameRules>? Changed;

    /// <summary>[settings] Something of the Game tab was chosen: how the settings change. The window remembers them.</summary>
    public event Action<Func<Settings, Settings>>? SettingChanged;

    /// <summary>[settings] "Unlock everything" was turned on or off: it is kept with the player.</summary>
    public event Action<bool>? AllOpenChanged;

    /// <param name="all">The settings of the game: the page has their tab too, lies over another page and goes back to it.</param>
    /// <param name="tab">The tab it opens with.</param>
    /// <param name="allOpen">Whether everything is unlocked for the player; null = nobody is signed in.</param>
    /// <param name="readOnly">A guest's look at the host's rules: every pick and slider shows what the lobby has but does nothing, and
    /// <see cref="Changed"/> never comes.</param>
    public RulesPage(GameRules rules, bool readOnly = false, Settings? all = null, int tab = OptionPages.RulesTab, bool? allOpen = null)
    {
        (_rules, _readOnly, _all, _tab) = (rules, readOnly, all, tab);
        _allOpen = allOpen;
        if (all is not null) PageParts.EscapeLeaves(this);
        Background = Sketch.Felt;
        if (NewLook.On)
        {
            Children.Add(_paper = new PaperHost());
            Lay();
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
        if (all is null) head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text(all is null ? "Sandbox Options" : "Settings", 28, Palette.Paper, bold: true));
        if (readOnly)
        {
            var host = PageParts.Text("The host sets these. You can look, not change.", 17, "#ffe7a6");
            host.VerticalAlignment = VerticalAlignment.Center;
            host.Margin = new Thickness(22, 4, 0, 0);
            AutomationProperties.SetAutomationId(host, "HostSetsThese");
            head.Children.Add(host);
        }
        Children.Add(head);

        // The bag: a row of tabs, the chosen one joined to the panel below it.
        var bag = new Grid { Width = BagWidth };
        bag.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bag.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(30, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        _rulesTab = new BackpackTab("Rules", Icons.Hourglass(), "Turn times and Fast PvP", "RulesTab");
        _statsTab = new BackpackTab("Wizard stats", Icons.Hat(), "The base stats of every wizard", "StatsTab");
        _rulesTab.Tapped += () => ShowTab(OptionPages.RulesTab);
        _statsTab.Tapped += () => ShowTab(OptionPages.StatsTab);
        if (all is not null)
        {
            _gameTab = new BackpackTab("Game", Icons.Hourglass(), "Sound, music and speed", "GameTab");
            _gameTab.Tapped += () => ShowTab(OptionPages.GameTab);
            tabs.Children.Add(_gameTab);
        }
        tabs.Children.Add(_rulesTab);
        tabs.Children.Add(_statsTab);
        Panel.SetZIndex(tabs, 1);
        bag.Children.Add(tabs);

        _bag = new StickerBorder
        {
            Padding = new Thickness(28, 20, 28, 22), CornerRadius = new CornerRadius(12),
            Background = BackpackTab.Inside, BorderBrush = Theme.Brush(Sketch.Rim), BorderThickness = new Thickness(3),
        };
        SetRow(_bag, 1);
        bag.Children.Add(_bag);

        // Both tabs are in the bag, the one not chosen hidden: the bag keeps one size whichever is shown.
        _rulesBody = RulesBody();
        _statsBody = StatsBody();
        var both = new Grid();
        both.Children.Add(_rulesBody);
        both.Children.Add(_statsBody);
        if (all is not null) both.Children.Add(_gameBody = GameBody());
        _bag.Child = both;

        var fit = new Viewbox
        {
            Child = bag, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 12, 20, 16),
        };
        SetRow(fit, 1);
        Children.Add(fit);
        Refresh();
        ShowTab(tab);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    internal GameRules Rules => _rules;

    /// <summary>True when this is a guest's look at the host's rules.</summary>
    internal bool IsReadOnly => _readOnly;

    /// <summary>True while the wizard stats are shown.</summary>
    internal bool ShowingStats => _tab == OptionPages.StatsTab;
    /// <summary>The tab that is open.</summary>
    internal int ShownTab => _tab;

    /// <summary>The slider of one stat (its id in <see cref="WizardStats.Sliders"/>).</summary>
    internal StatSlider SliderFor(string id) => _sliders.Single(s => s.Stat.Id == id);

    internal void ShowTab(bool stats) => ShowTab(stats ? OptionPages.StatsTab : OptionPages.RulesTab);

    internal void ShowTab(int open)
    {
        _tab = open;
        if (_paper is not null)
        {
            Lay();
            return;
        }
        (_rulesTab.On, _statsTab.On) = (_tab == OptionPages.RulesTab, _tab == OptionPages.StatsTab);
        _rulesBody.Visibility = _rulesTab.On ? Visibility.Visible : Visibility.Hidden;
        _statsBody.Visibility = _statsTab.On ? Visibility.Visible : Visibility.Hidden;
        if (_gameTab is null) return;
        _gameTab.On = _tab == OptionPages.GameTab;
        _gameBody!.Visibility = _gameTab.On ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>The settings changed on a page over this one, or in the duel below it.</summary>
    public void Heard(Settings now)
    {
        if (_all is not null) _all = now;
        if (!_readOnly) _rules = now.Rules;
        if (_paper is not null) { Lay(); return; }
        Refresh();
        foreach (var s in _sliders) s.Show(s.Stat.Get(_rules.Stats));
    }

    private void Choose(Func<Settings, Settings> change)
    {
        _all = change(_all!);
        if (_paper is not null) Lay(); else Refresh();
        SettingChanged?.Invoke(change);
    }

    private void ChooseAllOpen(bool on)
    {
        _allOpen = on;
        if (_paper is not null) Lay(); else Refresh();
        AllOpenChanged?.Invoke(on);
    }

    private void ChooseSpeed(PlaySpeed speed) => Choose(s => s with { Speed = speed });
    private void ChooseAddWon(bool on) => Choose(s => s with { AddWonCardsToDeck = on, LastCardPlace = null });
    private void ChooseEquip(bool on) => Choose(s => s with { EquipNewGear = on });
    private void ChooseKeepCopy(bool on) => Choose(s => s with { KeepRunSaveCopyAtEveryRewardPick = on });
    private static SoundButton SoundSlider(bool music) => new SoundButton(music) { FontSize = 26 }.With(b => AutomationProperties.SetAutomationId(b, music ? "SettingsMusic" : "SettingsSound"));
    private static void PutSounds(Paper p, double x, double y, double w, double h)
    {
        p.Put(SoundSlider(false), x, y, w, h);
        p.Put(SoundSlider(true), x + w + 20, y, w, h);
    }

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="OptionPages"/>, for both versions.</summary>
    private void Lay()
    {
        _sliders.Clear();
        foreach (var stat in WizardStats.Sliders) _sliders.Add(SliderOf(stat));
        void Back() => Closed?.Invoke();
        _paper!.Show(p =>
        {
            if (_tab == OptionPages.StatsTab) OptionPages.Stats(p, _sliders, _readOnly ? null : ResetStats, Back, ShowTab, _all is not null);
            else if (_tab == OptionPages.RulesTab || _all is not { } s) OptionPages.Rules(p, _rules, _readOnly ? null : Set, Back, ShowTab, _all is not null);
            else OptionPages.Game(p, new SettingRows("Settings")
            {
                SoundButtons = PutSounds, Speed = s.Speed, ChooseSpeed = ChooseSpeed, AddWon = s.AddWonCardsToDeck, ChooseAddWon = ChooseAddWon, Equip = s.EquipNewGear, ChooseEquip = ChooseEquip,
                KeepCopy = s.KeepRunSaveCopyAtEveryRewardPick, ChooseKeepCopy = ChooseKeepCopy,
                AllOpen = _allOpen == true, ChooseAllOpen = _allOpen is null ? null : ChooseAllOpen,
            }, Back, ShowTab);
        });
        _paper.Find("RulesTab")!.ToolTip = "Turn times and Fast PvP";
        _paper.Find("StatsTab")!.ToolTip = "The base stats of every wizard";
    }

    private void Set(GameRules rules)
    {
        _rules = rules;
        Lay();
        Changed?.Invoke(_rules);
    }

    private StatSlider SliderOf(WizardStats.Slider stat)
    {
        var slider = new StatSlider(stat, stat.Get(_rules.Stats)) { ReadOnly = _readOnly };
        slider.Moved += v => _rules = _rules with { Stats = stat.Set(_rules.Stats, v) };
        slider.LetGo += () => Changed?.Invoke(_rules);
        return slider;
    }

    /// <summary>[old look, settings] Sound, speed and the switches of a run.</summary>
    private FrameworkElement GameBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Sound and music", 20, Sketch.Heading, bold: true, bottom: 10));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16), Children = { SoundSlider(false), SoundSlider(true) } });
        body.Children.Add(PageParts.Text("Speed of a fight", 20, Sketch.Heading, bold: true, bottom: 10));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        foreach (var speed in Enum.GetValues<PlaySpeed>())
        {
            var pick = new StartScreen.PickButton(speed.ToString(), 110, null);
            AutomationProperties.SetAutomationId(pick, $"SettingsSpeed_{speed}");
            pick.Tapped += () => ChooseSpeed(speed);
            _speeds.Add((speed, pick));
            row.Children.Add(pick);
        }
        body.Children.Add(row);
        Switch("AddWon", "Add won cards to my deck", "In the Roguelike, a card you win or buy goes into your deck when it has room, and always into your collection. Off: only into your collection.", ChooseAddWon);
        Switch("EquipGear", "Put on new gear", "A piece you win or buy goes on when you can wear it and its place is empty, or it is of the same level or higher. Off: every piece goes to your bag.", ChooseEquip);
        Switch("KeepCopy", "Keep a copy of every save", "In the Roguelike, the game writes a copy each time you pick a reward, in run-copies beside your saved run. It keeps the newest 20.", ChooseKeepCopy);
        if (_allOpen is not null) Switch("AllOpen", "Unlock everything", SettingRows.AllOpenWords, ChooseAllOpen);
        return body;

        void Switch(string id, string name, string words, Action<bool> choose)
        {
            body.Children.Add(PageParts.Text(name, 20, Sketch.Heading, bold: true, bottom: 6));
            body.Children.Add(PageParts.Text(words, 16, bottom: 8).With(t => t.TextWrapping = TextWrapping.Wrap));
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            foreach (bool on in new[] { true, false })
            {
                var pick = new StartScreen.PickButton(on ? "On" : "Off", 110, null);
                AutomationProperties.SetAutomationId(pick, $"Settings{id}_{(on ? "On" : "Off")}");
                pick.Tapped += () => choose(on);
                _switches.Add((id, on, pick));
                line.Children.Add(pick);
            }
            body.Children.Add(line);
        }
    }

    private FrameworkElement RulesBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Time to choose", 20, Sketch.Heading, bold: true, bottom: 10));
        body.Children.Add(PageParts.Text("When the time is up, the wizard passes. When you host, your rules count for everybody.", 16, bottom: 10)
            .With(t => t.TextWrapping = TextWrapping.Wrap));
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

        cells[0].Children.Add(PageParts.Text("Fast PvP", 20, Sketch.Heading, bold: true, bottom: 6).With(t => t.Margin = new Thickness(0, 18, 0, 6)));
        cells[0].Children.Add(PageParts.Text("In duels against people, every attack has 20% more pierce, and damage grows by 10% each round, " +
            "up to 200%. Healing stays as it is.", 16, bottom: 10).With(t => t.TextWrapping = TextWrapping.Wrap));
        var fast = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new StartScreen.PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Duels against people are Fast PvP." : "Ordinary duels.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = _rules with { FastPvP = o };
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, o ? "FastPvPOn" : "FastPvPOff");
            _fast.Add((o, pick));
            fast.Children.Add(pick);
        }
        cells[0].Children.Add(fast);

        cells[1].Children.Add(PageParts.Text("Battle report", 20, Sketch.Heading, bold: true, bottom: 6).With(t => t.Margin = new Thickness(0, 18, 0, 6)));
        cells[1].Children.Add(PageParts.Text("After a duel, show what each wizard did: damage, healing, the biggest hit, who was knocked out, " +
            "and who did the most.", 16, bottom: 10).With(t => t.TextWrapping = TextWrapping.Wrap));
        var report = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new StartScreen.PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Show the report after a duel." : "No report after a duel.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = _rules with { ShowBattleReport = o };
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, o ? "BattleReportOn" : "BattleReportOff");
            _report.Add((o, pick));
            report.Children.Add(pick);
        }
        cells[1].Children.Add(report);

        cells[2].Children.Add(PageParts.Text("Minion places", 20, Sketch.Heading, bold: true, bottom: 6).With(t => t.Margin = new Thickness(0, 18, 0, 6)));
        cells[2].Children.Add(PageParts.Text("With this on, a minion stands just behind its wizard on a place of its own, so full sides (4 against 4, 8 against 8) can have minions too. " +
            "A Myth wizard has it beside its three on the free places.", 16, bottom: 10).With(t => t.TextWrapping = TextWrapping.Wrap));
        var pets = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new StartScreen.PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "A minion stands just behind its wizard, on a place of its own." : "Minions only on the free places.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = _rules with { PetPlaces = o };
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, o ? "PetPlacesOn" : "PetPlacesOff");
            _pets.Add((o, pick));
            pets.Children.Add(pick);
        }
        cells[2].Children.Add(pets);

        cells[3].Children.Add(PageParts.Text("Boss cheats", 20, Sketch.Heading, bold: true, bottom: 6).With(t => t.Margin = new Thickness(0, 18, 0, 6)));
        cells[3].Children.Add(PageParts.Text("Bosses cheat: they answer what you do out of turn and for nothing. With this off no boss cheats, in boss fights and in the Roguelike, but that fight or run earns no badge. A run keeps what it started with.", 16, bottom: 10).With(t => t.TextWrapping = TextWrapping.Wrap));
        var cheats = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new StartScreen.PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? "Bosses cheat." : "No boss cheats, and no badge for that fight or run.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = _rules with { BossCheats = o };
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, o ? "BossCheatsOn" : "BossCheatsOff");
            _cheats.Add((o, pick));
            cheats.Children.Add(pick);
        }
        cells[3].Children.Add(cheats);

        AddSwitch(cells[4], "Gear", "You wear the gear of your gearset in duels, boss fights and tournaments. With this off nobody wears any, computer wizards included. The Roguelike keeps its own gear.",
            "Gear", _gear, "People wear their gearsets.", "Nobody wears gear.", (r, on) => r with { Gear = on });
        AddSwitch(cells[5], "Gear for computer wizards", "Computer wizards wear gear too: a drawn set for the level of the duel, never of a higher level than the best piece you have found. The bosses keep what they have.",
            "ComputerGear", _computerGear, "Computer wizards wear gear too.", "Computer wizards wear no gear.", (r, on) => r with { ComputerGear = on });
        AddSwitch(cells[6], "Mana in the Roguelike", "You start with full mana in the Roguelike and every spell takes some of it. With this off spells cost no mana there, but that run earns no badge. A run keeps what it started with.",
            "RunMana", _mana, "Spells cost mana in the Roguelike.", "Spells cost no mana in the Roguelike, and no badge for that run.", (r, on) => r with { RunMana = on });
        return body;
    }

    /// <summary>A heading, what it does, and an Off and an On board (task 6.4).</summary>
    private void AddSwitch(Panel body, string heading, string words, string id, List<(bool On, StartScreen.PickButton Pick)> picks, string tipOn, string tipOff, Func<GameRules, bool, GameRules> set)
    {
        body.Children.Add(PageParts.Text(heading, 20, Sketch.Heading, bold: true, bottom: 6).With(t => t.Margin = new Thickness(0, 18, 0, 6)));
        body.Children.Add(PageParts.Text(words, 16, bottom: 10).With(t => t.TextWrapping = TextWrapping.Wrap));
        var row = new WrapPanel();
        foreach (bool on in new[] { false, true })
        {
            bool o = on;
            var pick = new StartScreen.PickButton(o ? "On" : "Off", minWidth: 70, tip: o ? tipOn : tipOff) { Margin = new Thickness(0, 0, 6, 6) };
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = set(_rules, o);
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, id + (o ? "On" : "Off"));
            picks.Add((o, pick));
            row.Children.Add(pick);
        }
        body.Children.Add(row);
    }

    private FrameworkElement StatsBody()
    {
        var body = new StackPanel();
        body.Children.Add(PageParts.Text("Wizard stats", 20, Sketch.Heading, bold: true, bottom: 6));
        body.Children.Add(PageParts.Text("These count for every wizard, computer wizards too. Bosses and minions keep their own. " +
            "When you host, your stats count for everybody.", 16, bottom: 12).With(t => t.TextWrapping = TextWrapping.Wrap));

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        var right = new StackPanel();
        SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);
        int half = (WizardStats.Sliders.Count + 1) / 2;
        for (int i = 0; i < WizardStats.Sliders.Count; i++)
        {
            var stat = WizardStats.Sliders[i];
            var slider = new StatSlider(stat, stat.Get(_rules.Stats)) { Margin = new Thickness(0, 5, 0, 5), ReadOnly = _readOnly };
            slider.Moved += v => _rules = _rules with { Stats = stat.Set(_rules.Stats, v) };
            slider.LetGo += () => Changed?.Invoke(_rules);
            _sliders.Add(slider);
            (i < half ? left : right).Children.Add(slider);
        }
        body.Children.Add(columns);

        var reset = PageParts.Button("Reset all", "ResetStats", ResetStats);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 14, 0, 0);
        if (_readOnly) reset.Visibility = Visibility.Collapsed;
        body.Children.Add(reset);
        return body;
    }

    /// <summary>Every stat back to where it starts.</summary>
    internal void ResetStats()
    {
        if (_readOnly) return;
        _rules = _rules with { Stats = new WizardStats() };
        foreach (var s in _sliders) s.Show(s.Stat.Default);
        Changed?.Invoke(_rules);
    }

    private UIElement Row(bool pve, string label)
    {
        var row = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        row.Children.Add(PageParts.Text(label, 17, Palette.Paper, bold: true, bottom: 4));
        var picks = new WrapPanel();
        foreach (int seconds in GameRules.TurnChoices)
        {
            int s = seconds;
            var pick = new StartScreen.PickButton(s == 0 ? "No limit" : $"{s} s", minWidth: 58,
                tip: s == 0 ? "Take as long as you like." : $"{s} seconds to choose a card.");
            pick.Margin = new Thickness(0, 0, 6, 6);
            pick.Tapped += () =>
            {
                if (_readOnly) return;
                _rules = pve ? _rules with { PvESeconds = s } : _rules with { PvPSeconds = s };
                Refresh();
                Changed?.Invoke(_rules);
            };
            if (_readOnly) Lock(pick);
            AutomationProperties.SetAutomationId(pick, $"{(pve ? "PvE" : "PvP")}Seconds{s}");
            _picks.Add((pve, s, pick));
            picks.Children.Add(pick);
        }
        row.Children.Add(picks);
        return row;
    }

    /// <summary>A pick that shows the host's choice but can not be clicked.</summary>
    private static void Lock(StartScreen.PickButton pick)
    {
        pick.IsHitTestVisible = false;
        pick.Focusable = false;
        pick.Cursor = Cursors.Arrow;
    }

    private void Refresh()
    {
        foreach (var (speed, pick) in _speeds) pick.On = speed == _all!.Speed;
        foreach (var (id, on, pick) in _switches) pick.On = on == (id switch { "AddWon" => _all!.AddWonCardsToDeck, "EquipGear" => _all!.EquipNewGear, "AllOpen" => _allOpen == true, _ => _all!.KeepRunSaveCopyAtEveryRewardPick });
        foreach (var (pve, seconds, pick) in _picks) pick.On = seconds == (pve ? _rules.PvESeconds : _rules.PvPSeconds);
        foreach (var (on, pick) in _fast) pick.On = on == _rules.FastPvP;
        foreach (var (on, pick) in _report) pick.On = on == _rules.ShowBattleReport;
        foreach (var (on, pick) in _pets) pick.On = on == _rules.PetPlaces;
        foreach (var (on, pick) in _cheats) pick.On = on == _rules.BossCheats;
        foreach (var (on, pick) in _gear) pick.On = on == _rules.Gear;
        foreach (var (on, pick) in _computerGear) pick.On = on == _rules.ComputerGear;
        foreach (var (on, pick) in _mana) pick.On = on == _rules.RunMana;
    }

    /// <summary>A tab of the bag: a picture and a word. The chosen one is the colour of the panel and joins it; the others are dark wood.</summary>
    internal sealed class BackpackTab : StartScreen.Tappable
    {
        /// <summary>The inside of the bag, and of the chosen tab.</summary>
        public static readonly Brush Inside = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9);

        private readonly TextBlock _word;
        private bool _on;

        public BackpackTab(string word, UIElement icon, string tip, string id)
        {
            Sticker = false;
            CornerRadius = new CornerRadius(12, 12, 0, 0);
            Width = 168;
            Margin = new Thickness(0, 0, 8, 0);
            VerticalAlignment = VerticalAlignment.Bottom;
            var inside = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (!NewLook.On) inside.Children.Add(new Viewbox { Child = icon, Height = 34, Margin = new Thickness(0, 0, 0, 3) });
            _word = PageParts.Text(word, 16, Sketch.Letters, bold: true);
            _word.HorizontalAlignment = HorizontalAlignment.Center;
            Sketch.OnBoard(_word);
            inside.Children.Add(_word);
            Child = inside;
            ToolTip = tip;
            AutomationProperties.SetAutomationId(this, id);
            AutomationProperties.SetName(this, word);
            MouseEnter += (_, _) => Restyle();
            MouseLeave += (_, _) => Restyle();
            if (NewLook.On) (TabColour, _word.FontSize, _word.MayBeCut) = (PageLook.TabColour(word), 22, true);
            Restyle();
        }

        public bool On
        {
            get => _on;
            set { _on = value; Restyle(); }
        }

        private void Restyle()
        {
            if (NewLook.On)
            {
                var (board, _, _) = Sketch.Board(_on, IsMouseOver);
                (Background, Width, Height, BorderThickness) = (board, double.NaN, _on ? 56 : 50, new Thickness(0));
                Margin = new Thickness(0, 0, 4, _on ? -3 : 0);
                Padding = new Thickness(PageLook.TabFace + 12, 0, 22, 0);
                return;
            }
            if (_on)
            {
                // Taller, the colour of the bag, and over the bag's top line, so it is one piece with it.
                (Background, BorderBrush, _word.Foreground) = (Inside, Theme.Brush(Sketch.Rim), Theme.Brush(Sketch.Heading));
                BorderThickness = new Thickness(3, 3, 3, 0);
                Height = 80;
                Margin = new Thickness(0, 0, 8, -7);
                Padding = new Thickness(10, 6, 10, 10);
            }
            else
            {
                var (wood, rim, letters) = Sketch.Board(false, IsMouseOver);
                (Background, BorderBrush, _word.Foreground) = (wood, rim, letters);
                BorderThickness = new Thickness(2.4, 2.4, 2.4, 0);
                Height = 68;
                Margin = new Thickness(0, 0, 8, 2);
                Padding = new Thickness(10, 5, 10, 4);
            }
        }
    }

    /// <summary>The little pictures of the tabs, drawn by us.</summary>
    private static class Icons
    {
        private static Path Part(string data, string fill) => new()
        {
            Data = Geometry.Parse(data), Fill = Theme.Brush(fill), Stroke = Sketch.PenBrush, StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round,
        };

        private static Canvas Picture(params Path[] parts)
        {
            var c = new Canvas { Width = 28, Height = 28 };
            foreach (var p in parts) c.Children.Add(p);
            return c;
        }

        public static UIElement Hourglass() => Picture(
            Part("M 6,4 H 22 C 22,10 16,12 15,14 C 16,16 22,18 22,24 H 6 C 6,18 12,16 13,14 C 12,12 6,10 6,4 Z", "#d6ecf2"),
            Part("M 9.5,8 H 18.5 C 17.5,10.5 15,12 14,13.4 C 13,12 10.5,10.5 9.5,8 Z M 8,24 C 9,20.5 12.5,19.4 14,18.2 C 15.5,19.4 19,20.5 20,24 Z", "#e8b44a")
                .With(p => p.StrokeThickness = 0),
            Part("M 3,1.5 H 25 V 4.5 H 3 Z M 3,23.5 H 25 V 26.5 H 3 Z", "#8a5424"));

        public static UIElement Hat() => Picture(
            Part("M 7,22 C 9,15 11,8 15,2 C 16,6 18.5,8 22,9 C 19.5,11 19,16 21,22 Z", "#5b3a96"),
            Part("M 1.5,23 C 6,19.6 22,19.6 26.5,23 C 22,26.4 6,26.4 1.5,23 Z", "#4a2f7a"),
            Part("M 7.4,19.6 C 11,18.4 17,18.4 20.6,19.6 L 20.9,21.4 C 17,20.4 11,20.4 7.1,21.4 Z", "#d9b558"),
            Part("M 13.5,10 L 14.6,12.3 L 17,12.6 L 15.2,14.2 L 15.7,16.6 L 13.5,15.4 L 11.3,16.6 L 11.8,14.2 L 10,12.6 L 12.4,12.3 Z", Sketch.Heading));
    }
}

/// <summary>One stat as a slider: its name and what it does, a dark track with a gold knob, and the value. Drag it, click the track, or use
/// the arrow keys (Home and End for the ends).</summary>
internal sealed class StatSlider : Grid
{
    private readonly Track _track;
    private readonly TextBlock _value;

    /// <summary>While it moves: the new value.</summary>
    public event Action<int>? Moved;
    /// <summary>When it is let go: the time to keep it.</summary>
    public event Action? LetGo;

    public StatSlider(WizardStats.Slider stat, int value)
    {
        Stat = stat;
        Value = Snap(value);
        Focusable = true;
        Background = Brushes.Transparent;
        ToolTip = $"{stat.Label}: {stat.Help} From {Words(stat, stat.Min)} to {Words(stat, stat.Max)}.";
        AutomationProperties.SetAutomationId(this, "Stat" + stat.Id);
        AutomationProperties.SetName(this, stat.Label);
        KeyDown += (_, e) =>
        {
            int? to = e.Key switch
            {
                Key.Left or Key.Down => Value - Stat.Step,
                Key.Right or Key.Up => Value + Stat.Step,
                Key.Home => Stat.Min,
                Key.End => Stat.Max,
                _ => null,
            };
            if (to is not { } v || _readOnly) return;
            Move(v);
            LetGo?.Invoke();
            e.Handled = true;
        };
        MouseLeftButtonDown += (_, _) => Focus();
        if (NewLook.On)
        {
            // The whole row is painted (OptionPages.Stat); the line lies on it.
            _value = new TextBlock { Text = Words(stat, Value) };
            FocusVisualStyle = null;
            Children.Add(_track = new Track(this) { Width = OptionPages.LineLong + 2 * OptionPages.Beside, Margin = new Thickness(OptionPages.LineAt - OptionPages.Beside, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
            GotKeyboardFocus += (_, _) => InvalidateVisual();
            LostKeyboardFocus += (_, _) => InvalidateVisual();
            return;
        }
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text(stat.Label, 17, Palette.Paper, bold: true));
        words.Children.Add(PageParts.Text(stat.Help, 13).With(t => t.TextWrapping = TextWrapping.Wrap));
        Children.Add(words);

        _track = new Track(this) { Height = 30, Margin = new Thickness(10, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        SetColumn(_track, 1);
        Children.Add(_track);

        _value = PageParts.Text("", 18, Sketch.Heading, bold: true);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        _value.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(_value, 2);
        Children.Add(_value);
        _value.Text = Words(stat, Value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (NewLook.On) OptionPages.Stat(new LookBoard(dc, this), Stat, Value, Shown, IsKeyboardFocused);
    }

    public WizardStats.Slider Stat { get; }
    public int Value { get; private set; }

    /// <summary>A guest's look at the host's value: it can not be moved by mouse, keys or <see cref="Move"/>.</summary>
    public bool ReadOnly
    {
        get => _readOnly;
        init
        {
            _readOnly = value;
            Focusable = !value;
            IsHitTestVisible = !value;
        }
    }
    private readonly bool _readOnly;

    /// <summary>What the value says: "120%", "+10%", "3".</summary>
    internal string Shown => _value.Text;

    internal static string Words(WizardStats.Slider stat, int v) =>
        stat.Unit == "" ? v.ToString() : stat.Min < 0 && v > 0 ? $"+{v}{stat.Unit}" : $"{v}{stat.Unit}";

    private int Snap(int v) => Math.Clamp(Stat.Min + (int)Math.Round((v - Stat.Min) / (double)Stat.Step, MidpointRounding.AwayFromZero) * Stat.Step, Stat.Min, Stat.Max);

    /// <summary>To a value as the player moves it (snapped to a step, kept in range).</summary>
    internal void Move(int v)
    {
        if (_readOnly) return;
        v = Snap(v);
        if (v == Value) return;
        Show(v);
        Moved?.Invoke(v);
    }

    /// <summary>A step or more to one side, as an arrow key does.</summary>
    internal void Nudge(int steps)
    {
        if (_readOnly) return;
        Move(Value + steps * Stat.Step);
        LetGo?.Invoke();
    }

    /// <summary>Shows a value without telling anyone.</summary>
    internal void Show(int v)
    {
        Value = Snap(v);
        _value.Text = Words(Stat, Value);
        _track.InvalidateVisual();
        InvalidateVisual();
    }

    private double Fraction(int v) => (v - Stat.Min) / (double)(Stat.Max - Stat.Min);

    private sealed class Track : FrameworkElement
    {
        private const double Knob = 9.5;
        private static readonly Brush Groove = Theme.Brush("#1a0d06"), Filled = Theme.Brush(Sketch.Rim), Mark = Theme.Brush(Sketch.Parchment);
        private static readonly Pen GroovePen = Frozen(new Pen(Theme.Brush(Sketch.RimDull), 1.4)), KnobPen = Frozen(new Pen(Sketch.PenBrush, 1.8));
        private static readonly Brush KnobFill = Frozen(new RadialGradientBrush((Color)ColorConverter.ConvertFromString("#fff0b0"),
            (Color)ColorConverter.ConvertFromString("#c99a2e")) { GradientOrigin = new Point(0.35, 0.3) });
        private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
        private readonly StatSlider _owner;

        public Track(StatSlider owner)
        {
            _owner = owner;
            Cursor = Cursors.Hand;
        }

        private double Left => NewLook.On ? OptionPages.Beside : Knob + 1;
        private double Right => Math.Max(Left + 1, ActualWidth - Left);
        private double X(int v) => Left + (Right - Left) * _owner.Fraction(v);

        protected override void OnRender(DrawingContext dc)
        {
            double y = ActualHeight / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (NewLook.On) return;
            dc.DrawRoundedRectangle(Groove, GroovePen, new Rect(Left - 4, y - 4.5, Right - Left + 8, 9), 4.5, 4.5);
            double from = X(Math.Clamp(0, _owner.Stat.Min, _owner.Stat.Max)), to = X(_owner.Value);
            if (Math.Abs(to - from) > 0.5)
                dc.DrawRoundedRectangle(Filled, null, new Rect(Math.Min(from, to), y - 3, Math.Abs(to - from), 6), 3, 3);
            double d = X(_owner.Stat.Default);                    // where it starts, a little mark
            dc.DrawRectangle(Mark, null, new Rect(d - 1, y + 7, 2, 6));
            dc.DrawEllipse(KnobFill, KnobPen, new Point(to, y), Knob, Knob);
        }

        private void MoveTo(double x)
        {
            var s = _owner.Stat;
            double f = Math.Clamp((x - Left) / (Right - Left), 0, 1);
            _owner.Move((int)Math.Round(s.Min + f * (s.Max - s.Min)));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _owner.Focus();
            CaptureMouse();
            MoveTo(e.GetPosition(this).X);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMouseCaptured) MoveTo(e.GetPosition(this).X);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture();
            _owner.LetGo?.Invoke();
            e.Handled = true;
        }
    }
}
