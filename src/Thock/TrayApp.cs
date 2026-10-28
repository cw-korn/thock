using System.Diagnostics;
using System.Reflection;
using Thock.Audio;
using Thock.Input;

namespace Thock;

/// <summary>The whole UI: a tray icon whose menu holds every setting.</summary>
sealed class TrayApp : ApplicationContext
{
    // How far sounds move left/right with the key's position; full width is too much on speakers.
    const float PanWidth = .6f;
    const int PreviewKey = 0x1E; // "A"

    readonly Settings _settings = Settings.Load();
    readonly ContextMenuStrip _menu = new();
    readonly SynchronizationContext _ui;
    readonly NotifyIcon _tray;
    readonly Icon _iconOn, _iconOff;
    readonly AudioEngine _audio;
    readonly KeyboardHook _hook;
    readonly ToolStripMenuItem _enabledItem;
    readonly ToolStripMenuItem _soundMenu;
    readonly ToolStripMenuItem _autoStartItem;
    string _packName = "";
    int _loadVersion;

    public TrayApp(string? welcome)
    {
        // The menu is the first Control created, which installs the WinForms SynchronizationContext.
        _ui = SynchronizationContext.Current!;
        (_iconOn, _iconOff) = LoadIcons();
        _audio = new AudioEngine(_settings.Volume);

        _menu.Items.Add(new ToolStripMenuItem("Thock") { Enabled = false, Font = new Font(_menu.Font, FontStyle.Bold) });
        _enabledItem = new ToolStripMenuItem("Sounds on", null, (_, _) => SetEnabled(!_settings.Enabled));
        _menu.Items.Add(_enabledItem);

        _soundMenu = new ToolStripMenuItem("Sound");
        _soundMenu.DropDownItems.Add(new ToolStripMenuItem("Loading…") { Enabled = false }); // gives it an arrow
        _soundMenu.DropDownOpening += (_, _) => FillSoundMenu();
        _menu.Items.Add(_soundMenu);

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Volume") { Enabled = false });
        _menu.Items.Add(VolumeSlider());
        _menu.Items.Add(Toggle("Key release sounds", () => _settings.KeyUpSounds, v => _settings.KeyUpSounds = v));
        _menu.Items.Add(Toggle("Stereo (sound follows the key)", () => _settings.StereoPan, v => _settings.StereoPan = v));

        _menu.Items.Add(new ToolStripSeparator());
        _autoStartItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => Installer.AutoStart = !Installer.AutoStart);
        _menu.Items.Add(_autoStartItem);
        if (Installer.IsInstalledCopy)
            _menu.Items.Add(new ToolStripMenuItem("Uninstall Thock…", null, (_, _) => Uninstall()));
        _menu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => ExitThread()));
        _menu.Opening += (_, _) => RefreshMenu();

        _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
        _tray.MouseUp += (_, e) =>
        {
            // NotifyIcon only opens its menu on right-click; open it on left-click too.
            if (e.Button == MouseButtons.Left)
                typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(_tray, null);
        };
        RefreshTray();

        var packs = PackLibrary.List();
        LoadPack(packs.Any(p => p.Id == _settings.Pack) ? _settings.Pack : PackLibrary.DefaultId, preview: false);

        _hook = new KeyboardHook();
        _hook.Key += OnKey;

        if (welcome != null) _tray.ShowBalloonTip(6000, "Thock is running", welcome, ToolTipIcon.None);
    }

    /// <summary>Safe to call from any thread.</summary>
    public void Quit() => _ui.Post(_ => ExitThread(), null);

    void OnKey(KeyEvent e)
    {
        if (!_settings.Enabled || (e.Up && !_settings.KeyUpSounds)) return;
        float pan = _settings.StereoPan ? KeyMap.Pan(e.ScanCode, e.Extended) * PanWidth : 0;
        _audio.Play(e.ScanCode, e.Extended, e.Up, pan);
    }

    void SetEnabled(bool on)
    {
        _settings.Enabled = on;
        _settings.Save();
        RefreshTray();
    }

    void FillSoundMenu()
    {
        _soundMenu.DropDownItems.Clear();
        foreach (var pack in PackLibrary.List())
            _soundMenu.DropDownItems.Add(new ToolStripMenuItem(pack.Name, null, (_, _) => SelectPack(pack.Id))
            {
                Checked = pack.Id == _settings.Pack,
            });
        _soundMenu.DropDownItems.Add(new ToolStripSeparator());
        _soundMenu.DropDownItems.Add(new ToolStripMenuItem("Get more sounds…", null, (_, _) => OpenPacksFolder()));
    }

    void SelectPack(string id)
    {
        if (!_settings.Enabled) SetEnabled(true);
        LoadPack(id, preview: true);
    }

    /// <summary>Decodes off the UI thread (a big pack takes a moment), then swaps it in.</summary>
    void LoadPack(string id, bool preview)
    {
        int version = ++_loadVersion;
        Task.Run(() => PackLibrary.Load(id)).ContinueWith(t => _ui.Post(_ =>
        {
            if (version != _loadVersion) return; // a newer choice won
            if (t.Exception != null)
            {
                Log.Write($"load pack {id}", t.Exception);
                _tray.ShowBalloonTip(5000, "Thock", $"Couldn't load that sound pack: {t.Exception.InnerException?.Message}", ToolTipIcon.Warning);
                if (id != PackLibrary.DefaultId) LoadPack(PackLibrary.DefaultId, false);
                return;
            }
            _audio.Pack = t.Result;
            _packName = t.Result.Name;
            _settings.Pack = id;
            _settings.Save();
            RefreshTray();
            if (preview) _audio.Play(PreviewKey, false, false, 0);
        }, null));
    }

    void OpenPacksFolder()
    {
        Directory.CreateDirectory(PackLibrary.UserDir);
        File.WriteAllText(Path.Combine(PackLibrary.UserDir, "README.txt"),
            "Add more keyboard sounds here.\r\n\r\n" +
            "Download any Mechvibes sound pack (for example from mechvibes.com), unzip it, and put its folder " +
            "in this folder. The folder must contain a config.json file.\r\n\r\n" +
            "Then pick it from Thock's tray menu under Sound.\r\n");
        Process.Start(new ProcessStartInfo(PackLibrary.UserDir) { UseShellExecute = true });
    }

    ToolStripControlHost VolumeSlider()
    {
        var slider = new TrackBar
        {
            Minimum = 0,
            Maximum = 100,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Width = 200,
            Height = 30,
            Value = (int)Math.Round(_settings.Volume * 100),
            BackColor = SystemColors.Window,
        };
        slider.ValueChanged += (_, _) =>
        {
            _settings.Volume = slider.Value / 100.0;
            _audio.Volume = _settings.Volume;
        };
        slider.MouseUp += (_, _) =>
        {
            _settings.Save();
            _audio.Play(PreviewKey, false, false, 0);
        };
        return new ToolStripControlHost(slider) { AutoSize = false, Width = 200, Height = 30 };
    }

    ToolStripMenuItem Toggle(string text, Func<bool> get, Action<bool> set)
    {
        var item = new ToolStripMenuItem(text) { Checked = get() };
        item.Click += (_, _) =>
        {
            set(!get());
            item.Checked = get();
            _settings.Save();
        };
        return item;
    }

    void RefreshMenu()
    {
        _enabledItem.Checked = _settings.Enabled;
        _autoStartItem.Checked = Installer.AutoStart;
        _soundMenu.Text = _packName == "" ? "Sound" : $"Sound: {_packName}";
    }

    void RefreshTray()
    {
        _tray.Icon = _settings.Enabled ? _iconOn : _iconOff;
        _tray.Text = !_settings.Enabled ? "Thock — muted" : _packName == "" ? "Thock" : $"Thock — {_packName}";
    }

    void Uninstall()
    {
        var answer = MessageBox.Show("Remove Thock from this PC?", "Thock", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        try { Installer.Uninstall(); }
        catch (Exception e) { Log.Write("uninstall", e); }
        ExitThread();
    }

    static (Icon On, Icon Off) LoadIcons()
    {
        using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("thock.ico")!;
        var on = new Icon(stream, SystemInformation.SmallIconSize);
        using var color = on.ToBitmap();
        using var grey = (Bitmap)ToolStripRenderer.CreateDisabledImage(color);
        return (on, Icon.FromHandle(grey.GetHicon()));
    }

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _hook.Dispose();
        // The audio stream isn't closed here: a misbehaving driver can hang while stopping, which
        // would leave Thock running invisibly. Windows releases it when the process exits.
        base.ExitThreadCore();
    }
}
