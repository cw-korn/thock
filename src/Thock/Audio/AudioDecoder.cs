using NLayer;
using NVorbis;

namespace Thock.Audio;

/// <summary>Mono audio at its original sample rate.</summary>
public sealed class Clip(float[] samples, int sampleRate)
{
    public float[] Samples { get; } = samples;
    public int SampleRate { get; } = sampleRate;

    /// <summary>A copy of [startMs, startMs + lengthMs), cleaned up for instant playback.</summary>
    public Clip Slice(double startMs, double lengthMs)
    {
        int start = Math.Clamp((int)(startMs * SampleRate / 1000), 0, Samples.Length);
        int length = Math.Clamp((int)(lengthMs * SampleRate / 1000), 0, Samples.Length - start);
        return new Clip(Samples.AsSpan(start, length).ToArray(), SampleRate).Tidy();
    }

    /// <summary>
    /// Drops leading silence (mp3 encoder padding alone is ~25 ms, which you'd feel as lag)
    /// and fades the edges so a clip cut mid-sound doesn't pop.
    /// </summary>
    public Clip Tidy()
    {
        var s = Samples;
        float peak = 0;
        foreach (var x in s) peak = Math.Max(peak, Math.Abs(x));
        if (peak == 0) return this;

        int first = 0;
        while (first < s.Length && Math.Abs(s[first]) < peak * .02f) first++;
        first = Math.Max(0, first - SampleRate / 1000);
        var result = s.AsSpan(first).ToArray();

        int fadeIn = Math.Min(result.Length, SampleRate / 2000);
        for (int i = 0; i < fadeIn; i++) result[i] *= (float)i / fadeIn;
        int fadeOut = Math.Min(result.Length, SampleRate * 3 / 1000);
        for (int i = 0; i < fadeOut; i++) result[result.Length - 1 - i] *= (float)i / fadeOut;
        return new Clip(result, SampleRate);
    }

    public float Peak()
    {
        float peak = 0;
        foreach (var x in Samples) peak = Math.Max(peak, Math.Abs(x));
        return peak;
    }

    public void Scale(float factor)
    {
        for (int i = 0; i < Samples.Length; i++) Samples[i] *= factor;
    }
}

/// <summary>Decodes the formats Mechvibes packs use (wav, ogg, mp3) to mono float.</summary>
public static class AudioDecoder
{
    public static Clip Decode(Stream stream, string fileName)
    {
        // Copy so every decoder gets a seekable stream regardless of where the file came from.
        var data = new MemoryStream();
        stream.CopyTo(data);
        data.Position = 0;

        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".ogg" => DecodeOgg(data),
            ".mp3" => DecodeMp3(data),
            ".wav" => DecodeWav(data),
            var ext => throw new NotSupportedException($"Can't play {ext} files ({fileName})"),
        };
    }

    static Clip DecodeOgg(Stream data)
    {
        using var reader = new VorbisReader(data, false);
        return Read((buf, n) => reader.ReadSamples(buf, 0, n), reader.Channels, reader.SampleRate);
    }

    static Clip DecodeMp3(Stream data)
    {
        var reader = new MpegFile(data);
        return Read((buf, n) => reader.ReadSamples(buf, 0, n), reader.Channels, reader.SampleRate);
    }

    static Clip Read(Func<float[], int, int> read, int channels, int sampleRate)
    {
        var mono = new List<float>();
        var buf = new float[4096 * channels];
        int n;
        while ((n = read(buf, buf.Length)) > 0)
            for (int i = 0; i + channels <= n; i += channels)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++) sum += buf[i + c];
                mono.Add(sum / channels);
            }
        return new Clip([.. mono], sampleRate);
    }

    static Clip DecodeWav(Stream data)
    {
        using var r = new BinaryReader(data);
        if (new string(r.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not a WAV file");
        r.ReadInt32();
        if (new string(r.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not a WAV file");

        int format = 0, channels = 0, sampleRate = 0, bits = 0;
        while (data.Position + 8 <= data.Length)
        {
            string id = new(r.ReadChars(4));
            int size = r.ReadInt32();
            long next = data.Position + size + (size & 1);
            if (id == "fmt ")
            {
                format = r.ReadInt16();
                channels = r.ReadInt16();
                sampleRate = r.ReadInt32();
                r.ReadInt32();
                r.ReadInt16();
                bits = r.ReadInt16();
                if (format == 0xFFFE && size >= 26)
                {
                    r.ReadInt16();
                    r.ReadInt16();
                    r.ReadInt32();
                    format = r.ReadInt16(); // the sub-format GUID starts with the real format tag
                }
            }
            else if (id == "data")
            {
                if (channels == 0) throw new InvalidDataException("WAV data before format");
                int bytesPerSample = bits / 8;
                int frames = Math.Min(size, (int)(data.Length - data.Position)) / (bytesPerSample * channels);
                var mono = new float[frames];
                for (int f = 0; f < frames; f++)
                {
                    float sum = 0;
                    for (int c = 0; c < channels; c++) sum += ReadSample(r, format, bits);
                    mono[f] = sum / channels;
                }
                return new Clip(mono, sampleRate);
            }
            data.Position = next;
        }
        throw new InvalidDataException("WAV file has no audio");
    }

    static float ReadSample(BinaryReader r, int format, int bits) => (format, bits) switch
    {
        (3, 32) => r.ReadSingle(),
        (1, 8) => (r.ReadByte() - 128) / 128f,
        (1, 16) => r.ReadInt16() / 32768f,
        (1, 24) => ((r.ReadByte() << 8 | r.ReadByte() << 16 | r.ReadByte() << 24) >> 8) / 8388608f,
        (1, 32) => r.ReadInt32() / 2147483648f,
        _ => throw new NotSupportedException($"Unsupported WAV format {format}/{bits}-bit"),
    };
}
