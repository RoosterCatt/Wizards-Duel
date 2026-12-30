using System;
using System.IO;
using System.Linq;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Where the settings, the players and the crash log live: <c>LocalApplicationData/WizardsDuel</c>, the Gl2D copy of the WPF <c>AppPaths</c> (the WPF one is internal to
/// that program). .NET maps LocalApplicationData to <c>~/.local/share</c> on Linux, so the folder there is <c>~/.local/share/WizardsDuel</c>.
/// </summary>
public static class GlAppPaths
{
    public static string Folder => Path.Combine(Local, s_name);

    private static string s_name = "WizardsDuel";
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>The test program is known by its name; the released game uses the player's real saves.</summary>
    internal static bool IsTest(string? program) => TestFolderOf(program) is not null;

    /// <summary>The folder a test program writes into, null for the released game.</summary>
    internal static string? TestFolderOf(string? program) =>
        new[] { "3D test", "tower test", "lanes test" }.FirstOrDefault(name => Path.GetFileName(program)?.Contains(name, StringComparison.OrdinalIgnoreCase) == true) is { } test ? $"WizardsDuel {test}" : null;

    /// <summary>A test program (of the 3D career mode, of the tower, of Monster Lanes) writes into a folder of its own, so the player's real saves stay as they are. The first time it takes a copy of them along.</summary>
    public static void UseTestFolder(string name)
    {
        string own = Path.Combine(Local, name);
        if (!Directory.Exists(own)) CopyFirst(Path.Combine(Local, "WizardsDuel"), own);
        s_name = name;
    }

    /// <summary>Copies the settings and the players. All of it or nothing: it is put in its place when it is complete.</summary>
    internal static void CopyFirst(string from, string to)
    {
        string half = to + ".new";
        if (Directory.Exists(half)) Directory.Delete(half, true);           // only ever ours: a copy that was cut off
        Directory.CreateDirectory(half);
        if (File.Exists(Path.Combine(from, "settings.json"))) File.Copy(Path.Combine(from, "settings.json"), Path.Combine(half, "settings.json"));
        string players = Path.Combine(from, "players");
        if (Directory.Exists(players))
            foreach (string file in Directory.EnumerateFiles(players, "*", SearchOption.AllDirectories))
            {
                string at = Path.Combine(half, "players", Path.GetRelativePath(players, file));
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                File.Copy(file, at);
            }
        Directory.Move(half, to);
    }

    public static string ErrorLog => Path.Combine(Folder, "error.log");

    /// <summary>Why a line to other players was lost (<see cref="ArcanaDuel.Play.Net.NetLog"/>).</summary>
    public static string ConnectionLog => Path.Combine(Folder, "connection-log.txt");

    /// <summary>Appends a crash to the log beside the settings. Never throws.</summary>
    public static void LogError(string context, Exception ex) => LogError(Folder, context, ex);

    /// <summary>The same into the <c>error.log</c> of another folder (tests write into a folder of their own, never the player's). Never throws.</summary>
    internal static void LogError(string folder, string context, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "error.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {context}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Nothing more we can do; the screen still shows a plain message.
        }
    }
}
