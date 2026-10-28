using Thock.Audio;
using Thock.Input;

// Types a short sentence (with a typo fixed by Backspace) on each bundled pack and writes
// preview/<pack>.wav, mixed the same way the app mixes: resampled with slight pitch
// variation and panned by key position.

const int Rate = 48000;
var packsDir = args.Length > 0 ? args[0] : "packs/bundled";
var outDir = args.Length > 1 ? args[1] : "preview";
Directory.CreateDirectory(outDir);

var scans = new Dictionary<char, int>();
void Row(string chars, int firstScan)
{
    for (int i = 0; i < chars.Length; i++) scans[chars[i]] = firstScan + i;
}
Row("qwertyuiop", 0x10);
Row("asdfghjkl", 0x1E);
Row("zxcvbnm", 0x2C);
scans[' '] = 0x39;
scans[','] = 0x33;
scans['.'] = 0x34;
scans['\b'] = 0x0E;
scans['\n'] = 0x1C;
scans['^'] = 0x2A; // left shift

const string Text = "^hello, this is thovk\b\bck.\n^it sounds like a real keyboard\n";

foreach (var dir in Directory.GetDirectories(packsDir).Order())
{
    var pack = SoundPack.Load(path =>
    {
        var file = Path.Combine(dir, path);
        return File.Exists(file) ? File.OpenRead(file) : null;
    }, Path.GetFileName(dir));

    var rng = new Random(7);
    var mix = new double[Rate * 20 * 2];
    double t = 0.3;
    foreach (char c in Text)
    {
        int scan = scans[c];
        float pan = KeyMap.Pan(scan, false) * .6f;
        float gain = .9f + .2f * (float)rng.NextDouble();
        Add(mix, pack.Pick(scan, false, false, rng), t, gain, pan, rng);
        Add(mix, pack.Pick(scan, false, true, rng), t + .07 + rng.NextDouble() * .05, gain, pan, rng);
        t += c == ' ' ? .14 + rng.NextDouble() * .08
            : c == '\b' ? .22
            : c == '\n' ? .9
            : .07 + rng.NextDouble() * .09;
    }
    var path = Path.Combine(outDir, Path.GetFileName(dir) + ".wav");
    WriteWav(path, mix, Math.Min((int)((t + 1) * Rate), mix.Length / 2));
    Console.WriteLine($"{pack.Name,-28} {path}  peak {mix.Max(Math.Abs):F2}");
}

static void Add(double[] mix, Clip? clip, double at, float gain, float pan, Random rng)
{
    if (clip == null) return;
    double a = (pan + 1) * Math.PI / 4;
    double l = Math.Cos(a) * Math.Sqrt(2) * gain, r = Math.Sin(a) * Math.Sqrt(2) * gain;
    double step = (double)clip.SampleRate / Rate * (1 + (rng.NextDouble() * 2 - 1) * .025);
    var d = clip.Samples;
    int start = (int)(at * Rate);
    double pos = 0;
    for (int i = 0; (int)pos + 1 < d.Length && 2 * (start + i) + 1 < mix.Length; i++, pos += step)
    {
        int idx = (int)pos;
        double s = d[idx] + (d[idx + 1] - d[idx]) * (pos - idx);
        mix[2 * (start + i)] += s * l;
        mix[2 * (start + i) + 1] += s * r;
    }
}

static void WriteWav(string path, double[] stereo, int frames)
{
    using var w = new BinaryWriter(File.Create(path));
    int bytes = frames * 4;
    w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
    w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
    w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
    w.Write("data"u8); w.Write(bytes);
    for (int i = 0; i < frames * 2; i++)
        w.Write((short)Math.Clamp(stereo[i] * 32767 * .7, -32768, 32767));
}
