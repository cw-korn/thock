using System.Text.Json;

namespace Thock;

sealed class Settings
{
    public bool Enabled { get; set; } = true;
    public string Pack { get; set; } = "";
    public double Volume { get; set; } = .7;
    public bool KeyUpSounds { get; set; } = true;
    public bool StereoPan { get; set; } = true;

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Thock");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
            if (s != null)
            {
                s.Volume = Math.Clamp(s.Volume, 0, 1);
                return s;
            }
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) { Log.Write("load settings", e); }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Log.Write("save settings", e); }
    }
}

static class Log
{
    public static void Write(string what, Exception? e = null)
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            var path = Path.Combine(Settings.Dir, "error.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:s} {what}: {e}{Environment.NewLine}");
        }
        catch { }
    }
}
