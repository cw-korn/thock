using System.Reflection;

namespace Thock.Audio;

/// <summary>
/// Sound packs built into the exe, plus any Mechvibes pack folders the user drops into
/// %APPDATA%\Thock\packs.
/// </summary>
static class PackLibrary
{
    public sealed record Entry(string Id, string Name);

    const string UserPrefix = "user:";

    // Order shown in the menu; the first is the default.
    static readonly string[] BundledOrder =
    [
        "cream-travel", "holy-pandas", "mxbrown-travel", "mxblue-travel", "nk-cream",
        "topre-purple-hybrid-pbt", "eg-oreo", "cherrymx-blue-abs", "cherrymx-black-pbt",
    ];

    public static string DefaultId => BundledOrder[0];
    public static string UserDir => Path.Combine(Settings.Dir, "packs");

    static readonly Assembly Assembly = typeof(PackLibrary).Assembly;

    // Resource names look like "packs/cream-travel/press/GENERIC_R0.mp3"; normalised because
    // MSBuild uses the build machine's path separator.
    static readonly Dictionary<string, string> Resources = Assembly.GetManifestResourceNames()
        .Where(n => n.Replace('\\', '/').StartsWith("packs/"))
        .ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

    public static List<Entry> List()
    {
        var bundled = Resources.Keys.Select(k => k.Split('/')[1]).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => Array.IndexOf(BundledOrder, id) switch { < 0 => int.MaxValue, var i => i })
            .Select(id => new Entry(id, SoundPack.ReadName(Opener(id), id)));

        IEnumerable<Entry> user = Directory.Exists(UserDir)
            ? Directory.GetDirectories(UserDir)
                .Where(dir => File.Exists(Path.Combine(dir, "config.json")))
                .Select(dir => UserPrefix + Path.GetFileName(dir))
                .Select(id => new Entry(id, SoundPack.ReadName(Opener(id), id[UserPrefix.Length..])))
                .OrderBy(e => e.Name)
            : [];

        return [.. bundled, .. user];
    }

    public static SoundPack Load(string id) => SoundPack.Load(Opener(id), id);

    static Func<string, Stream?> Opener(string id)
    {
        if (id.StartsWith(UserPrefix))
        {
            var dir = Path.Combine(UserDir, id[UserPrefix.Length..]);
            return path =>
            {
                var file = Path.Combine(dir, path);
                return File.Exists(file) ? File.OpenRead(file) : null;
            };
        }
        return path => Resources.TryGetValue($"packs/{id}/{path.Replace('\\', '/')}", out var name)
            ? Assembly.GetManifestResourceStream(name)
            : null;
    }
}
