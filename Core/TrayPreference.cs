namespace DjiMic;

public enum TrayMode { Transmitter1, Transmitter2, Both }

public sealed class TrayPreference(string directory)
{
    private readonly string path = Path.Combine(directory, "tray-mode.txt");

    public TrayMode Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 64) return TrayMode.Transmitter1;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Trim() switch
            {
                nameof(TrayMode.Transmitter2) => TrayMode.Transmitter2,
                nameof(TrayMode.Both) => TrayMode.Both,
                _ => TrayMode.Transmitter1
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return TrayMode.Transmitter1;
        }
    }

    public bool Save(TrayMode mode)
    {
        string temp = Path.Combine(directory, Path.GetRandomFileName());
        bool created = false;
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                using var writer = new StreamWriter(stream);
                writer.Write(mode.ToString());
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { if (created) File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}
