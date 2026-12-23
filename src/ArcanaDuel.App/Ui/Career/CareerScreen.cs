using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>Career mode in the window: the world to walk in, and the backpack over it. What needs another page (a fight, the bazaar, the deck editor) is asked of the window.</summary>
internal sealed class CareerScreen : Grid
{
    private readonly CareerView _view;
    private readonly PlaySpeed _speed;
    private BackpackPopup? _popup;
    private bool _equip;

    public event Action<BazaarPlace>? ShopWanted;
    public event Action? DeckWanted;
    public event Action? LeaveWanted;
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

    private void Open(CareerDoor door)
    {
        World.LetGo();
        switch (door)
        {
            case CareerDoor.Bazaar: ShopWanted?.Invoke(BazaarPlace.Gear); break;
            case CareerDoor.Potions: ShopWanted?.Invoke(BazaarPlace.Potions); break;
            case CareerDoor.Deck: DeckWanted?.Invoke(); break;
            case CareerDoor.Backpack: OpenBackpack(BackpackPopup.Tab.Gear); break;
            default: LeaveWanted?.Invoke(); break;
        }
    }

    internal void OpenBackpack(BackpackPopup.Tab tab)
    {
        if (_popup is not null) return;
        var popup = new BackpackPopup(World.Game.Mine.Wizard, _speed, tab, World.Game.Pack, false, false, _equip) { Online = CareerWords.SaveLead, LeaveWords = CareerWords.Leave };
        popup.Closed += CloseBackpack;
        popup.RunChanged += run => World.Game.Change(World.Game.Mine with { Wizard = run });
        popup.DeckEditWanted += () => DeckWanted?.Invoke();
        popup.QuitWanted += () => LeaveWanted?.Invoke();
        popup.SpeedChosen += s => SpeedChosen?.Invoke(s);
        popup.EquipGearChosen += on => { _equip = World.Equip = on; EquipGearChosen?.Invoke(on); };
        (_popup, World.Paused) = (popup, true);
        Children.Add(popup);
    }

    private void CloseBackpack()
    {
        if (_popup is not { } popup) return;
        (_popup, World.Paused) = (null, false);
        Children.Remove(popup);
        _view.Focus();
    }
}
