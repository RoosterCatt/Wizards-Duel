using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>Career mode in the window: the world to walk in, and the backpack over it. What needs another page (a fight, the bazaar, the deck editor) is asked of the window.</summary>
internal sealed class CareerScreen : Grid, IHearsSettings
{
    private readonly CareerView _view;
    private PlaySpeed _speed;
    private BackpackPopup? _popup;
    private bool _equip;

    public event Action<BazaarPlace>? ShopWanted;
    public event Action? DeckWanted;
    public event Action? LeaveWanted;
    /// <summary>Quit to the main menu, and quit the game: from the settings of the backpack.</summary>
    public event Action? MainMenuWanted, QuitWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    public event Action<bool>? EquipGearChosen;

    public CareerScreen(CareerGame game, PlaySpeed speed, bool equip)
    {
        (_speed, _equip) = (speed, equip);
        World = new CareerWorld(game) { Equip = equip };
        World.Sound += what => Sound.Sounds.Play(what);
        World.DoorWanted += Open;
        _view = new CareerView(World);
        AutomationProperties.SetAutomationId(_view, "Career");
        Children.Add(_view);
    }

    public CareerWorld World { get; }
    internal BackpackPopup? Popup => _popup;

    internal void Open(CareerDoor door)
    {
        World.LetGo();
        switch (door)
        {
            case CareerDoor.Bazaar: ShopWanted?.Invoke(BazaarPlace.Gear); break;
            case CareerDoor.Potions: ShopWanted?.Invoke(BazaarPlace.Potions); break;
            case CareerDoor.Deck: DeckWanted?.Invoke(); break;
            case CareerDoor.Backpack: OpenBackpack(BackpackPopup.Tab.Gear); break;
            case CareerDoor.Stats: OpenBackpack(BackpackPopup.Tab.Stats); break;
            case CareerDoor.Settings: OpenBackpack(BackpackPopup.Tab.Settings); break;
            case CareerDoor.Save: OpenBackpack(BackpackPopup.Tab.Save); break;
            case CareerDoor.MainMenu: MainMenuWanted?.Invoke(); break;
            case CareerDoor.Map: World.OpenMap(); break;
            case CareerDoor.QuitGame: QuitWanted?.Invoke(); break;
            default: LeaveWanted?.Invoke(); break;
        }
    }

    internal void OpenBackpack(BackpackPopup.Tab tab)
    {
        if (_popup is not null) return;
        var popup = new BackpackPopup(World.Game.Mine.Wizard, _speed, tab, World.Game.Pack, false, false, _equip) { Online = CareerWords.SaveLead, LeaveWords = CareerWords.Leave, Map = () => { CloseBackpack(); World.OpenMap(); },
            WaysOut = (() => { CloseBackpack(); World.Menu(CareerDoor.MainMenu); }, () => { CloseBackpack(); World.Menu(CareerDoor.QuitGame); }) };
        popup.Closed += CloseBackpack;
        popup.RunChanged += run => World.Game.Change(World.Game.Mine with { Wizard = run });
        popup.DeckEditWanted += () => DeckWanted?.Invoke();
        popup.QuitWanted += () => { CloseBackpack(); World.Menu(); };
        popup.SpeedChosen += s => { _speed = s; SpeedChosen?.Invoke(s); };
        popup.EquipGearChosen += on => { _equip = World.Equip = on; EquipGearChosen?.Invoke(on); };
        (_popup, World.Paused) = (popup, true);
        Children.Add(popup);
    }

    /// <summary>The keys of the books also work while the backpack is open: to its other pages, to the map, and the same key again closes it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled)
        {
            // The keys are with the page and not with the walk: Esc does here what it does there, and never leaves the game.
            e.Handled = true;
            if (_popup is not null) CloseBackpack();
            else { World.Key(CareerKey.Back, true); World.Key(CareerKey.Back, false); }
            return;
        }
        base.OnKeyDown(e);
        if (e.Handled || _popup is not { } popup || CareerView.KeyOf(e.Key) is not { } key || key < CareerKey.Map) return;
        e.Handled = true;
        BackpackPopup.Tab? tab = key switch { CareerKey.Bag => BackpackPopup.Tab.Gear, CareerKey.Stats => BackpackPopup.Tab.Stats, _ => null };
        if (tab is { } to && to != popup.Shown) popup.Show(to);
        else
        {
            CloseBackpack();
            if (tab is null) World.Key(key, true);
            if (tab is null) World.Key(key, false);
        }
    }

    public void Heard(Settings now)
    {
        (_speed, _equip, World.Equip) = (now.Speed, now.EquipNewGear, now.EquipNewGear);
        _popup?.Heard(now);
    }

    /// <summary>The settings lie over the page: nobody walks on.</summary>
    internal bool Covered
    {
        get => _covered;
        set
        {
            _covered = value;
            if (value) World.LetGo();
            World.Paused = value || _popup is not null;
        }
    }

    private bool _covered;

    private void CloseBackpack()
    {
        if (_popup is not { } popup) return;
        (_popup, World.Paused) = (null, _covered);
        Children.Remove(popup);
        _view.Focus();
    }
}
