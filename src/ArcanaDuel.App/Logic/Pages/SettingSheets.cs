using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What the settings of the game show and what their boards do: the same sheets on the settings page and in the backpack (user, 2026-12-29).</summary>
/// <param name="Id">What the names of the boards begin with.</param>
internal sealed record SettingRows(string Id)
{
    /// <summary>Puts the two sliders there: the left top corner of the first, and how large one is.</summary>
    public required Action<Paper, double, double, double, double> SoundButtons { get; init; }
    public PlaySpeed Speed { get; init; }
    public required Action<PlaySpeed> ChooseSpeed { get; init; }
    public bool AddWon { get; init; }
    /// <summary>Null = there is no such sheet.</summary>
    public Action<bool>? ChooseAddWon { get; init; }
    public bool Equip { get; init; }
    public required Action<bool> ChooseEquip { get; init; }
    public bool KeepCopy { get; init; }
    /// <summary>Null = there is no such sheet.</summary>
    public Action<bool>? ChooseKeepCopy { get; init; }
    /// <summary>The folder of the copies.</summary>
    public string Copies { get; init; } = "run-copies beside your saved run";
    /// <summary>"Unlock everything" (<see cref="Unlocks"/>).</summary>
    public bool AllOpen { get; init; }
    /// <summary>Null = there is no such sheet: nobody is signed in.</summary>
    public Action<bool>? ChooseAllOpen { get; init; }
    public const string AllOpenWords = "Opens floors, gear and monster cards. While it is on, you earn no badges and keep nothing you win.";
    /// <summary>Opens the Sandbox options. Null = there is no such sheet.</summary>
    public Action? Sandbox { get; init; }
}

internal static class SettingSheets
{
    private const double Top = 212;

    /// <summary>Lays the sheets out one below the other and gives where the next one can begin.</summary>
    /// <param name="more">The page has more below them: they stand closer.</param>
    public static double Lay(Paper p, SettingRows r, bool more = false)
    {
        int count = 3 + (r.ChooseAddWon is null ? 0 : 1) + (r.ChooseKeepCopy is null ? 0 : 1) + (r.Sandbox is null ? 0 : 1) + (r.ChooseAllOpen is null ? 0 : 1), at = 0;
        bool close = more || count > 5;
        double step = close ? 136 : 162;
        r.SoundButtons(p, 1810 - 520, Sheet("Sound and music", "How loud the game and its music are. In a duel, M turns the sounds off and on, N the music.", "#ffe0d0"), 250, 74);
        PlaySpeed[] speeds = [PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant];
        p.Pick(speeds, s => s.ToString(), s => $"{r.Id}Speed_{s}", s => s == r.Speed, r.ChooseSpeed, 1810 - 528, Sheet("Speed of a fight", "How fast the spells play. In a duel with others, everybody there has to agree.", "#fff0b8"), 166, 74, 10, 30);
        if (r.ChooseAddWon is { } add)
            OnOff("AddWon", r.AddWon, add, Sheet("Add won cards to my deck", "In the Roguelike, a card you win or buy goes into your deck when it has room, and always into your collection. Off: only into your collection.", "#e4f4d8"));
        OnOff("EquipGear", r.Equip, r.ChooseEquip, Sheet("Put on new gear", "A piece you win or buy goes on when you can wear it and its place is empty, or it is of the same level or higher. Off: every piece goes to your bag.", "#e0ecff"));
        if (r.ChooseKeepCopy is { } keep)
            OnOff("KeepCopy", r.KeepCopy, keep, Sheet("Keep a copy of every save", $"In the Roguelike, the game writes a copy each time you pick a reward, in {r.Copies}. It keeps the newest 20.", "#e8dcf8"));
        if (r.ChooseAllOpen is { } unlock)
            OnOff("AllOpen", r.AllOpen, unlock, Sheet("Unlock everything", SettingRows.AllOpenWords, "#ffd9ec"));
        if (r.Sandbox is { } sandbox)
            p.Button($"{r.Id}Sandbox", "Open", 1810 - 250, Sheet("Sandbox and unlocks", "The rules of your duels: time to choose, Fast PvP, gear, the numbers of every wizard. Of these only Boss cheats and Mana count in a run, as they were when it began.", "#fbeab4"), 250, 74, sandbox, 30, Paper.Purple);
        return Top + at * step;

        double Sheet(string name, string words, string colour)
        {
            double y = Top + at++ * step;
            p.Sheet(80, y, 1764, step - 16, colour, lift: 6);
            p.Title(name, 116, y + (close ? 7 : 20), close ? 32 : 36, room: 1000);
            p.Text(words, 118, y + (close ? 71 : 88), close ? 20 : 22, bold: false, room: 1090, lines: 2);
            return y + (close ? 23 : 36);
        }

        void OnOff(string id, bool on, Action<bool> choose, double y) =>
            p.Pick([true, false], v => v ? "On" : "Off", v => $"{r.Id}{id}_{(v ? "On" : "Off")}", v => v == on, choose, 1810 - 250, y, 120, 74, 10, 30);
    }
}
