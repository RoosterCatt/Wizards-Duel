using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>The seven slots: continue a wizard, make a new one, delete one, or walk with friends.</summary>
internal sealed class CareerHome : CareerPage
{
    private readonly CareerStore _store;
    private readonly string _player;
    private readonly ContentPack _pack;
    private IReadOnlyList<CareerSlot> _slots;
    private int? _new, _delete;
    private string _school = "fire";

    /// <summary>A slot is played: the career in it, or a new one of this school.</summary>
    public event Action<int, string?>? Chosen;
    /// <summary>Friends are invited into the world of this slot.</summary>
    public event Action<int>? InviteWanted;
    /// <summary>The wizard of this slot goes to a friend's world.</summary>
    public event Action<int>? JoinWanted;
    public event Action? Closed;

    /// <param name="only">In a lobby: a slot is only picked, for this purpose.</param>
    public CareerHome(CareerStore store, string player, ContentPack pack, string? lastSchool = null, string? only = null)
    {
        (_store, _player, _pack, Only) = (store, player, pack, only);
        if (Palette.IsMainSchool(lastSchool)) _school = lastSchool!;
        _slots = store.All(player);
    }

    /// <summary>What the page says when a slot is picked for friends, or null.</summary>
    public string? Only { get; }
    public string Note { get; set; } = "";
    public int? Selected { get; private set; }
    internal IReadOnlyList<CareerSlot> Slots => _slots;

    protected override void Draw()
    {
        var on = Kit.On;
        PageLook.DeskOf(on, Kit.W, Kit.H);
        Kit.Heading(CareerWords.Title, 60, 46, 52);
        Kit.Words(Only ?? CareerWords.Lead, 64, 122, Kit.W - 420, 26, "#fff6e0");
        Kit.Button("Back", "Back", Kit.W - 260, 48, 200, 62, () => Closed?.Invoke(), colour: PaperLook.Purple);

        // Four above, three below: every wizard on a sheet of its own.
        double gap = 26, w = Math.Min(420, (Kit.W - 120 - 3 * gap) / 4), h = Math.Min(410, (Kit.H - 250 - gap) / 2), top = 206;
        for (int i = 0; i < _slots.Count; i++)
        {
            int row = i / 4, col = i % 4, n = row == 0 ? 4 : 3;
            double left = (Kit.W - (n * w + (n - 1) * gap)) / 2 + col * (w + gap);
            Slot(_slots[i], left, top + row * (h + gap), w, h);
        }
        if (Note.Length > 0) Kit.Line(Note, Kit.W / 2, Kit.H - 16, 24, "#ffe27a", .5, room: Kit.W - 100);
        if (_new is { } slot) NewWizard(slot);
        if (_delete is { } gone) Delete(gone);
    }

    private void Slot(CareerSlot slot, double x, double y, double w, double h)
    {
        int n = slot.Number;
        bool over = Kit.IsOver(x, y, w, h);
        Kit.Sheet(x, y, w, h, slot.Career is { } c ? PageLook.Tile(Palette.SchoolColour(c.School), false) : "#f1e6cc", tape: 1, lift: over ? 14 : 8);
        if (slot.Career is not { } career)
        {
            Kit.On.Words(slot.Problem is null ? CareerWords.EmptySlot : "Damaged", x + w / 2, y + 60, 30, slot.Problem is null ? Inked.Grey : Inked.Red);
            if (slot.Problem is { } why) Kit.Words(why, x + 30, y + 120, w - 60, 22, CareerKit.Bad, .5);
            else Kit.Wizard("storm", "", x + w / 2, y + h - 100, 1.05, lighter: .82);
            if (slot.Problem is null) Kit.Button($"New_{n}", "New wizard", x + w / 2 - 125, y + h - 84, 250, 60, () => { (_new, Note) = (n, ""); });
            else Kit.Button($"Delete_{n}", "Delete", x + w / 2 - 90, y + h - 84, 180, 60, () => _delete = n, colour: PaperLook.Purple);
            return;
        }
        var place = CareerMap.For(career.At);
        Kit.Wizard(career.School, CareerKit.Wearing(career.Wizard, _pack), x + w * .24, y + h - 96, 1.32, hop: over ? Math.Abs(Math.Sin(Kit.Time * 5)) * 8 : 0);
        double left = x + w * .46, room = w * .5;
        Kit.Heading($"Level {career.Level}", left, y + 40, 30, room: room);
        Kit.Line($"{Palette.SchoolName(career.School)} wizard", left, y + 104, 22, room: room);
        double at = y + 118;
        at += Kit.Words(place.Name, left, at, room, 20, CareerKit.Quiet);
        int arcs = Enumerable.Range(1, 5).Count(a => career.IsCleared(CareerMap.ArcId(a)));
        for (int a = 0; a < 5; a++) Kit.On.Piece("place.star", a < arcs ? "#ffcf3f" : "#b9ab98", left + 16 + a * 34, at + 24, .85, new Placed(a >= arcs, a < arcs ? 0 : .45));
        Kit.Line($"{career.Wizard.Gold} gold", left, at + 66, 20, room: room);
        double by = y + h - 82, bw = w - 48;
        if (Only is null)
        {
            Kit.Button($"Continue_{n}", "Continue", x + 24, by, bw * .62, 58, () => Chosen?.Invoke(n, null));
            Kit.Button($"Friends_{n}", "Friends", x + 24 + bw * .64, by, bw * .36, 58, () => Selected = Selected == n ? null : n, colour: PaperLook.Blue);
            Kit.Spot($"Delete_{n}", x + w - 46, y + 10, 36, 36, () => _delete = n, "Delete this wizard");
            Kit.On.Words("x", x + w - 28, y + 17, 20, Kit.IsOver(x + w - 46, y + 10, 36, 36) ? Inked.Red : Inked.Grey);
            if (Selected != n) return;
            Kit.Sheet(x + 14, by - 150, w - 28, 142, "#cfe6f4", lift: 12);
            Kit.Button($"Invite_{n}", "Friends come to me", x + 32, by - 138, w - 64, 56, () => InviteWanted?.Invoke(n), colour: PaperLook.Blue);
            Kit.Button($"Join_{n}", "I go to a friend", x + 32, by - 76, w - 64, 56, () => JoinWanted?.Invoke(n), colour: PaperLook.Blue);
        }
        else Kit.Button($"Continue_{n}", "Take this wizard", x + 24, by, bw, 58, () => Chosen?.Invoke(n, null));
    }

    private void NewWizard(int slot)
    {
        Shade(() => _new = null);
        double w = Math.Min(1340, Kit.W - 60), h = 560, x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, tape: 2, lift: 14);
        Kit.Spot("NewSheet", x, y, w, h, () => { });
        Kit.Heading(CareerWords.NewWizard, x + w / 2, y + 40, 38, .5);
        double step = (w - 80) / Palette.SchoolOrder.Count;
        for (int i = 0; i < Palette.SchoolOrder.Count; i++)
        {
            string school = Palette.SchoolOrder[i];
            double cx = x + 40 + step * (i + .5);
            bool chosen = school == _school;
            if (chosen) Kit.Sheet(cx - step / 2 + 6, y + 100, step - 12, 330, PageLook.Tile(Palette.SchoolColour(school), false), edge: PageLook.PosterChosen);
            Kit.Wizard(school, "", cx, y + 366, 1.35, hop: chosen ? Math.Abs(Math.Sin(Kit.Time * 4)) * 9 : 0);
            Kit.Line(Palette.SchoolName(school), cx, y + 410, 26, align: .5);
            Kit.Spot($"School_{school}", cx - step / 2, y + 100, step, 330, () => _school = school);
        }
        Kit.Button("NewStart", "Start", x + w / 2 - 260, y + h - 104, 250, 72, () => { _new = null; Chosen?.Invoke(slot, _school); });
        Kit.Button("NewCancel", "Cancel", x + w / 2 + 10, y + h - 104, 250, 72, () => _new = null);
    }

    private void Delete(int slot)
    {
        Shade(() => _delete = null);
        double w = 720, h = 260, x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, tape: 1, lift: 14);
        Kit.Spot("DeleteSheet", x, y, w, h, () => { });
        Kit.Words(CareerWords.DeleteQuestion, x + 40, y + 50, w - 80, 28, align: .5);
        Kit.Button("DeleteYes", "Delete it", x + w / 2 - 250, y + h - 104, 240, 68, () =>
        {
            _delete = null;
            Note = _store.Hold(_player, slot) is not { } held ? CareerWords.HeldElsewhere : Gone(held) ? "" : "It could not be deleted.";
            _slots = _store.All(_player);

            bool Gone(IDisposable it) { using (it) return _store.Delete(_player, slot); }
        });
        Kit.Button("DeleteNo", "Keep it", x + w / 2 + 10, y + h - 104, 240, 68, () => _delete = null, colour: PaperLook.Purple);
    }

    /// <summary>Darkens the page under a sheet; a click beside the sheet closes it.</summary>
    private void Shade(Action close)
    {
        Kit.Cover();
        Kit.On.Shape(FormattableString.Invariant($"M0 0 H{Kit.W:0} V{Kit.H:0} H0 Z"), "#140a1cb0");
        Kit.Spot("Shade", 0, 0, Kit.W, Kit.H, close);
    }

    protected override void KeyPressed(CareerKey key)
    {
        if (key != CareerKey.Back) return;
        if (_new is not null || _delete is not null) (_new, _delete) = (null, null);
        else Closed?.Invoke();
    }
}
