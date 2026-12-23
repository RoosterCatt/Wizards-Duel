using System;
using System.IO;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Where the settings, the players and the crash log live: <c>LocalApplicationData/WizardsDuel</c>, the Gl2D copy of the WPF <c>AppPaths</c> (the WPF one is internal to
/// that program). .NET maps LocalApplicationData to <c>~/.local/share</c> on Linux, so the folder there is <c>~/.local/share/WizardsDuel</c>.
/// </summary>
public static class GlAppPaths
{
    public static string Folder
    {
        get
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "WizardsDuel");
        }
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
