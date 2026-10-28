using System.Text.Json;
using System.Text.RegularExpressions;

namespace Thock.Audio;

/// <summary>
/// A keyboard sound pack in Mechvibes format: a config.json mapping key codes either to
/// slices of one long recording ("single") or to separate files ("multi"). Version 2 packs
/// add release sounds ("14-up") and a set of default press variations.
/// </summary>
public sealed class SoundPack
{
    const float TargetPeak = .5f, MaxPeak = .75f;

    // Letter keys, used as stand-ins for keys a pack has no recording of.
    static readonly int[] LetterCodes = [.. Enumerable.Range(0x10, 10), .. Enumerable.Range(0x1E, 9), .. Enumerable.Range(0x2C, 7)];

    readonly Dictionary<int, Clip[]> _press, _release;
    readonly Clip[] _defaultPress, _defaultRelease;

    public string Name { get; }

    SoundPack(string name, Dictionary<int, Clip[]> press, Dictionary<int, Clip[]> release, Clip[] defaultPress, Clip[] defaultRelease)
    {
        Name = name;
        _press = press;
        _release = release;
        _defaultPress = defaultPress;
        _defaultRelease = defaultRelease;
    }

    public Clip? Pick(int scanCode, bool extended, bool up, Random rng)
    {
        var map = up ? _release : _press;
        foreach (int code in KeyCodes(scanCode, extended))
            if (map.TryGetValue(code, out var clips)) return clips[rng.Next(clips.Length)];
        var fallback = up ? _defaultRelease : _defaultPress;
        return fallback.Length > 0 ? fallback[rng.Next(fallback.Length)] : null;
    }

    /// <summary>Mechvibes uses libuiohook codes: the scan code, with a prefix for extended keys.</summary>
    static IEnumerable<int> KeyCodes(int scan, bool extended)
    {
        if (extended)
        {
            yield return 0x0E00 | scan;
            yield return 0xE000 | scan;
            yield return 0xEE00 | scan;
        }
        yield return scan;
    }

    /// <summary>Reads just the display name, without decoding any audio.</summary>
    public static string ReadName(Func<string, Stream?> open, string fallback)
    {
        try
        {
            using var config = open("config.json");
            if (config == null) return fallback;
            using var doc = JsonDocument.Parse(config, JsonOptions);
            return String(doc.RootElement, "name") ?? fallback;
        }
        catch { return fallback; }
    }

    /// <param name="open">Opens a file by its path inside the pack, or returns null if missing.</param>
    public static SoundPack Load(Func<string, Stream?> open, string fallbackName)
    {
        using var config = open("config.json") ?? throw new FileNotFoundException("Sound pack has no config.json");
        using var doc = JsonDocument.Parse(config, JsonOptions);
        var root = doc.RootElement;

        var files = new Dictionary<string, Clip>();
        Clip? File(string path)
        {
            if (files.TryGetValue(path, out var clip)) return clip;
            using var stream = open(path);
            if (stream == null) return null;
            return files[path] = AudioDecoder.Decode(stream, path).Tidy();
        }

        var press = new Dictionary<int, List<Clip>>();
        var release = new Dictionary<int, List<Clip>>();
        void Add(string key, Clip? clip)
        {
            if (clip == null) return;
            bool up = key.EndsWith("-up");
            if (!int.TryParse(up ? key[..^3] : key, out int code)) return;
            var map = up ? release : press;
            if (!map.TryGetValue(code, out var list)) map[code] = list = [];
            list.Add(clip);
        }

        var defines = root.TryGetProperty("defines", out var d) ? d : default;
        var allClips = new HashSet<Clip>(ReferenceEqualityComparer.Instance);

        if (String(root, "key_define_type") == "single")
        {
            // Not tidied: trimming the whole recording would shift every slice's offset.
            using var stream = open(String(root, "sound") ?? "") ?? throw new FileNotFoundException("Sound pack audio file is missing");
            var sprite = AudioDecoder.Decode(stream, String(root, "sound")!);
            var slices = new Dictionary<(double, double), Clip>();
            if (defines.ValueKind == JsonValueKind.Object)
                foreach (var key in defines.EnumerateObject())
                {
                    if (key.Value.ValueKind != JsonValueKind.Array || key.Value.GetArrayLength() < 2) continue;
                    var range = (key.Value[0].GetDouble(), key.Value[1].GetDouble());
                    if (!slices.TryGetValue(range, out var clip)) slices[range] = clip = sprite.Slice(range.Item1, range.Item2);
                    Add(key.Name, clip);
                }
            allClips.UnionWith(slices.Values);
        }
        else if (defines.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in defines.EnumerateObject())
                if (key.Value.ValueKind == JsonValueKind.String)
                    Add(key.Name, File(key.Value.GetString()!));
        }

        // Version 2 packs give default sounds as a pattern like "press/GENERIC_R{0-4}.mp3".
        Clip[] Defaults(string property) =>
            String(root, "key_define_type") == "single" ? [] : [.. ExpandPattern(String(root, property)).Select(File).OfType<Clip>()];
        var defaultPress = Defaults("sound");
        var defaultRelease = Defaults("soundup");
        if (defaultPress.Length == 0)
            defaultPress = [.. LetterCodes.Where(press.ContainsKey).SelectMany(c => press[c])];

        allClips.UnionWith(files.Values);
        Normalise(allClips, press.Values.SelectMany(l => l).Concat(defaultPress));

        return new SoundPack(String(root, "name") ?? fallbackName,
            press.ToDictionary(p => p.Key, p => p.Value.ToArray()),
            release.ToDictionary(p => p.Key, p => p.Value.ToArray()),
            defaultPress, defaultRelease);
    }

    /// <summary>
    /// Packs are recorded at wildly different levels; bring a typical press to the same peak,
    /// and tame the odd clip (often Space or a release) that was recorded far louder.
    /// </summary>
    static void Normalise(IEnumerable<Clip> all, IEnumerable<Clip> presses)
    {
        var peaks = presses.Select(c => c.Peak()).Where(p => p > 0).Order().ToArray();
        if (peaks.Length == 0) return;
        float scale = TargetPeak / peaks[peaks.Length / 2];
        foreach (var clip in all)
        {
            float peak = clip.Peak() * scale;
            clip.Scale(peak > MaxPeak ? scale * MaxPeak / peak : scale);
        }
    }

    static IEnumerable<string> ExpandPattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern)) yield break;
        var m = Regex.Match(pattern, @"\{(\d+)-(\d+)\}");
        if (!m.Success)
        {
            yield return pattern;
            yield break;
        }
        for (int i = int.Parse(m.Groups[1].Value); i <= int.Parse(m.Groups[2].Value); i++)
            yield return pattern[..m.Index] + i + pattern[(m.Index + m.Length)..];
    }

    static string? String(JsonElement e, string property) =>
        e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static readonly JsonDocumentOptions JsonOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
}
