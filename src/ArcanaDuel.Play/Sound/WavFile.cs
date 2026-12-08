namespace ArcanaDuel.Play.Sound;

/// <summary>Writes a sound as a .wav file, to listen to it outside the game.</summary>
public static class WavFile
{
    public static void Write(string path, Clip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var both = new short[clip.Left.Length * 2];
        for (int i = 0; i < clip.Left.Length; i++) (both[2 * i], both[2 * i + 1]) = ((short)(clip.Left[i] * 32767), (short)(clip.Right[i] * 32767));
        Write(path, both);
    }

    /// <param name="both">Left and right by turns.</param>
    public static void Write(string path, short[] both)
    {
        ArgumentNullException.ThrowIfNull(both);
        using var w = new BinaryWriter(File.Create(path));
        int bytes = both.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Clip.Rate); w.Write(Clip.Rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (short s in both) w.Write(s);
    }

    /// <summary>Every sound and the music into a folder, one file each, named after what it is.</summary>
    public static void WriteAll(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var id in SoundBook.All())
            Write(Path.Combine(folder, $"{id.What}{(id.School is null ? "" : " " + id.School)}{(id.Short ? " (fast)" : "")}.wav"), SoundBook.Get(id));
        Write(Path.Combine(folder, "Music.wav"), Music.Loop);
    }
}
