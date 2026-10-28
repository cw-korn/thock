using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Thock.Audio;

/// <summary>
/// Keeps a low-latency WASAPI stream open on the default output device and follows it when
/// it changes (headphones plugged in, Bluetooth connects) or breaks (sleep, driver reset).
/// Must be created and used on the UI thread.
/// </summary>
sealed class AudioEngine : IDisposable, IMMNotificationClient
{
    const int LatencyMs = 40;

    readonly SynchronizationContext _ui;
    readonly MMDeviceEnumerator _devices = new();
    readonly System.Windows.Forms.Timer _reopen = new();
    readonly Random _rng = new();
    WasapiOut? _out;
    Mixer? _mixer;
    float _volume;

    public AudioEngine(double volume)
    {
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create on the UI thread");
        Volume = volume;
        _reopen.Tick += (_, _) => { _reopen.Stop(); Open(); };
        _devices.RegisterEndpointNotificationCallback(this);
        Open();
    }

    /// <summary>0 … 1 slider position; squared so the slider feels even to the ear.</summary>
    public double Volume
    {
        set
        {
            _volume = (float)(value * value);
            if (_mixer != null) _mixer.Volume = _volume;
        }
    }

    public SoundPack? Pack { get; set; }

    public void Play(int scanCode, bool extended, bool up, float pan)
    {
        var mixer = _mixer;
        var clip = Pack?.Pick(scanCode, extended, up, _rng);
        if (mixer == null || clip == null) return;
        mixer.Trigger(clip, .9f + .2f * (float)_rng.NextDouble(), pan, 1 + (_rng.NextDouble() * 2 - 1) * .025);
    }

    void Open()
    {
        Close();
        try
        {
            var device = _devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            // Render in the device's exact mix format so nothing between us and the speakers converts it.
            var format = device.AudioClient.MixFormat;
            Log.Write($"audio device \"{device.FriendlyName}\": {format.Encoding} {format.SampleRate} Hz, " +
                $"{format.Channels} ch, {format.BitsPerSample} bit ({format.GetType().Name})");
            _mixer = new Mixer(format.SampleRate) { Volume = _volume };
            // Timer-driven rather than event-driven: a little more latency, far fewer driver quirks.
            _out = new WasapiOut(device, AudioClientShareMode.Shared, false, LatencyMs);
            _out.PlaybackStopped += (_, e) =>
            {
                if (e.Exception == null) return;
                Log.Write("playback stopped", e.Exception);
                ReopenSoon(2000);
            };
            _out.Init(new DeviceFormatAdapter(_mixer, format));
            _out.Play();
        }
        catch (Exception e)
        {
            // Usually just "no output device right now"; keep trying quietly.
            Log.Write("audio open failed", e);
            Close();
            ReopenSoon(3000);
        }
    }

    void ReopenSoon(int delayMs) => _ui.Post(_ =>
    {
        _reopen.Stop();
        _reopen.Interval = delayMs;
        _reopen.Start();
    }, null);

    void Close()
    {
        var output = _out;
        _out = null;
        _mixer = null;
        if (output == null) return;
        try { output.Stop(); } catch { }
        output.Dispose();
    }

    public void Dispose()
    {
        try { _devices.UnregisterEndpointNotificationCallback(this); } catch { }
        _reopen.Dispose();
        Close();
        _devices.Dispose();
    }

    // Called on a COM thread by Windows.
    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia) ReopenSoon(250);
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId) { }
    void IMMNotificationClient.OnDeviceRemoved(string deviceId) { }
    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
}
