using NAudio.Wave;

namespace Thock.Audio;

/// <summary>
/// Converts the mixer's stereo float into the output device's own shared-mode format
/// (channel count and sample type), so Windows and any vendor audio enhancements never
/// have to convert it themselves.
/// </summary>
sealed class DeviceFormatAdapter : IWaveProvider
{
    static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    readonly ISampleProvider _source;
    readonly int _channels, _bytesPerSample;
    readonly bool _float;
    float[] _stereo = [];

    public WaveFormat WaveFormat { get; }

    public DeviceFormatAdapter(ISampleProvider stereoSource, WaveFormat device)
    {
        _source = stereoSource;
        WaveFormat = device;
        _channels = device.Channels;
        _bytesPerSample = device.BitsPerSample / 8;
        _float = device.Encoding == WaveFormatEncoding.IeeeFloat
            || (device is WaveFormatExtensible ext && ext.SubFormat == FloatSubFormat);
        if (_float && _bytesPerSample != 4) throw new NotSupportedException($"Unusual device format: {device}");
        if (!_float && _bytesPerSample is not (2 or 3 or 4)) throw new NotSupportedException($"Unusual device format: {device}");
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        int frames = count / (_channels * _bytesPerSample);
        if (_stereo.Length < frames * 2) _stereo = new float[frames * 2];
        _source.Read(_stereo, 0, frames * 2);

        var span = buffer.AsSpan(offset);
        int p = 0;
        for (int f = 0; f < frames; f++)
        {
            float left = _stereo[2 * f], right = _stereo[2 * f + 1];
            for (int c = 0; c < _channels; c++)
            {
                // Front left/right come first in every Windows channel layout; the rest stay silent.
                float s = _channels == 1 ? (left + right) / 2 : c == 0 ? left : c == 1 ? right : 0;
                Write(span[p..], s);
                p += _bytesPerSample;
            }
        }
        return p;
    }

    void Write(Span<byte> dest, float s)
    {
        if (_float)
        {
            BitConverter.TryWriteBytes(dest, s);
            return;
        }
        s = Math.Clamp(s, -1f, 1f);
        switch (_bytesPerSample)
        {
            case 2:
                BitConverter.TryWriteBytes(dest, (short)(s * short.MaxValue));
                break;
            case 3:
                int v = (int)(s * 8388607);
                dest[0] = (byte)v;
                dest[1] = (byte)(v >> 8);
                dest[2] = (byte)(v >> 16);
                break;
            default:
                BitConverter.TryWriteBytes(dest, (int)(s * int.MaxValue));
                break;
        }
    }
}
