using System.Runtime.InteropServices;

namespace ArcanaDuel.Render.Windowing;

/// <summary>Text to take along to other programs and back (an address for a friend). Only Windows has it so far.</summary>
public static partial class Clipboard
{
    public static bool Works => OperatingSystem.IsWindows() || Other is not null;

    /// <summary>For tests: they never touch what the player has copied.</summary>
    internal static (Func<string?> Read, Func<string, bool> Write)? Other;

    /// <summary>The most letters one paste brings.</summary>
    private const int Most = 400;

    /// <summary>The text there, or null.</summary>
    public static string? Text() => Other is { } o ? o.Read() : OperatingSystem.IsWindows() ? Read() : null;

    /// <summary>Puts a text there. False when another program holds it.</summary>
    public static bool Put(string text) => Other is { } o ? o.Write(text) : OperatingSystem.IsWindows() && Write(text);

    /// <summary>The letters a paste types: one line, no control characters.</summary>
    internal static IEnumerable<char> Typed() => (Text() ?? "").Trim().TakeWhile(c => c is not ('\r' or '\n')).Where(c => c >= ' ' && c != '\u007f').Take(Most);

    private const uint UnicodeText = 13, Moveable = 2;

    private static bool Opened()
    {
        for (int i = 0; i < 5; i++)
        {
            if (OpenClipboard(0)) return true;
            Thread.Sleep(5);
        }
        return false;
    }

    private static string? Read()
    {
        if (!Opened()) return null;
        try
        {
            nint held = GetClipboardData(UnicodeText);
            nint at = held == 0 ? 0 : GlobalLock(held);
            if (at == 0) return null;
            try
            {
                int room = (int)Math.Min(GlobalSize(held) / 2, 1 << 16), n = 0;
                while (n < room && Marshal.ReadInt16(at, n * 2) != 0) n++;
                return Marshal.PtrToStringUni(at, n);
            }
            finally { GlobalUnlock(held); }
        }
        finally { CloseClipboard(); }
    }

    private static bool Write(string text)
    {
        if (!Opened()) return false;
        try
        {
            nint mine = GlobalAlloc(Moveable, (nuint)(text.Length + 1) * 2);
            nint at = mine == 0 ? 0 : GlobalLock(mine);
            if (at == 0) { if (mine != 0) GlobalFree(mine); return false; }
            Marshal.Copy(text.ToCharArray(), 0, at, text.Length);
            Marshal.WriteInt16(at, text.Length * 2, 0);
            GlobalUnlock(mine);
            if (EmptyClipboard() && SetClipboardData(UnicodeText, mine) != 0) return true;       // the memory is Windows' own now
            GlobalFree(mine);
            return false;
        }
        finally { CloseClipboard(); }
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool OpenClipboard(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseClipboard();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EmptyClipboard();
    [LibraryImport("user32.dll")] private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32.dll")] private static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalFree(nint memory);
    [LibraryImport("kernel32.dll")] private static partial nint GlobalLock(nint memory);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalUnlock(nint memory);
    [LibraryImport("kernel32.dll")] private static partial nuint GlobalSize(nint memory);
}
