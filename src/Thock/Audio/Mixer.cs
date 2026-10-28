using System.Collections.Concurrent;
using NAudio.Wave;

namespace Thock.Audio;

/// <summary>Mixes one-shot key sounds into the continuous stereo stream WASAPI pulls from.</summary>
sealed class Mixer(int sampleRate) : ISampleProvider
{
    const int MaxVoices = 48;

    sealed class Voice(float[] data, double step, float left, float right)
    {
        public readonly float[] Data = data;
        public readonly double Step = step;
        public readonly float Left = left, Right = right;
        public double Position;
    }

    // Filled on the UI thread, drained on the audio thread.
    readonly ConcurrentQueue<Voice> _pending = new();
    readonly List<Voice> _active = [];
    volatile float _volume = .5f;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);

    public float Volume { get => _volume; set => _volume = value; }

    /// <param name="pitch">Playback speed; small random changes keep repeated keys from sounding identical.</param>
    /// <param name="pan">-1 (left) … 1 (right), equal-power.</param>
    public void Trigger(Clip clip, float gain, float pan, double pitch)
    {
        double angle = (pan + 1) * Math.PI / 4;
        _pending.Enqueue(new Voice(clip.Samples, (double)clip.SampleRate / sampleRate * pitch,
            (float)(Math.Cos(angle) * Math.Sqrt(2) * gain),
            (float)(Math.Sin(angle) * Math.Sqrt(2) * gain)));
    }

    public int Read(float[] buffer, int offset, int count)
    {
        Array.Clear(buffer, offset, count);
        while (_pending.TryDequeue(out var v))
        {
            _active.Add(v);
            if (_active.Count > MaxVoices) _active.RemoveAt(0);
        }

        float volume = _volume;
        int frames = count / 2;
        for (int n = _active.Count - 1; n >= 0; n--)
        {
            var v = _active[n];
            var d = v.Data;
            float l = v.Left * volume, r = v.Right * volume;
            double pos = v.Position;
            // Linear interpolation resamples the clip's rate (and pitch) to the device's rate.
            for (int i = 0; i < frames; i++, pos += v.Step)
            {
                int idx = (int)pos;
                if (idx + 1 >= d.Length) break;
                float frac = (float)(pos - idx);
                float s = d[idx] + (d[idx + 1] - d[idx]) * frac;
                buffer[offset + 2 * i] += s * l;
                buffer[offset + 2 * i + 1] += s * r;
            }
            v.Position = pos;
            if ((int)pos + 1 >= d.Length) _active.RemoveAt(n);
        }

        for (int i = offset; i < offset + count; i++) buffer[i] = SoftClip(buffer[i]);
        return count;
    }

    /// <summary>Linear up to 0.8, then rounds off smoothly instead of hard clipping fast typing.</summary>
    static float SoftClip(float x)
    {
        float a = Math.Abs(x);
        if (a <= .8f) return x;
        return Math.Sign(x) * (.8f + .2f * MathF.Tanh((a - .8f) / .2f));
    }
}
