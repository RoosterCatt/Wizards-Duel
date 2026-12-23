using System.IO;
namespace ArcanaDuel.App.Ui;

/// <summary>Where settings and the crash log live: %LOCALAPPDATA%\WizardsDuel (app2d-spec §4).</summary>
internal static class AppPaths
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
    public static void LogError(string context, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(ErrorLog,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {context}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Nothing more we can do; the UI still shows a plain message.
        }
    }
}
