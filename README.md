# Thock

Mechanical keyboard sounds for Windows laptops, in the spirit of Klack on macOS.
A tray app: every key press and release plays a real recorded switch sound, panned left or
right by where the key sits on the keyboard.

![Thock's tray menu, with the list of switch sounds open](docs/preview.png)

Built-in sounds: Creamy, Holy Panda, MX Brown, MX Blue, NK Cream, Topre, EG Oreo,
Cherry MX Blue and Cherry MX Black. The first four have separate press and release
recordings, like Klack.

More sounds: any [Mechvibes](https://mechvibes.com/) sound pack works. Tray menu →
*Sound → Get more sounds…* opens `%APPDATA%\Thock\packs`. Unzip a pack's folder (the one
with `config.json`) into it and pick it from the menu.

## Installing on Windows

**[Download Thock.exe](https://github.com/cw-korn/thock/releases/latest/download/Thock.exe)**
(64-bit Windows 10 or 11)

1. Open the downloaded `Thock.exe`. If the browser warns that the file isn't commonly
   downloaded, choose to keep it.
2. If Windows says **"Windows protected your PC"**, click **More info → Run anyway** (it
   appears because the app isn't code-signed).
3. Click **Yes** to install. That's it: Thock starts now and with every login.

Click the pink keycap in the tray (the **^** next to the clock) to pick a sound, change the
volume or mute it. Drag the icon out of the ^ area onto the taskbar to keep it visible.

- **Update:** download `Thock.exe` again and run it the same way. It closes the old one and replaces it.
- **Uninstall:** tray menu → *Uninstall Thock…*
- Nothing needs admin rights. It lives in `%LOCALAPPDATA%\Programs\Thock`, settings in
  `%APPDATA%\Thock`.

## Building (works on macOS too)

Needs the .NET 10 SDK.

```bash
dotnet publish src/Thock -c Release -o dist
```

That creates `dist/Thock.exe`. To publish a new version for everyone, push a version tag. GitHub
builds it, test-installs it on Windows and adds it to the
[releases](https://github.com/cw-korn/thock/releases):

```bash
git tag v0.2.0 && git push origin v0.2.0
```

Hear the sounds without Windows: this writes `preview/<pack>.wav`.

```bash
dotnet run --project tools/Preview
```

Regenerate the icon: `python3 tools/make_icon.py` (needs Pillow).

## How it works

- [KeyboardHook.cs](src/Thock/Input/KeyboardHook.cs): a `WH_KEYBOARD_LL` hook reports key
  down/up only. Keys are never stored or logged. Auto-repeat and software-injected keys
  are ignored.
- [SoundPack.cs](src/Thock/Audio/SoundPack.cs): reads Mechvibes packs (single-file and
  per-key, v1 and v2 with release sounds), decodes wav/ogg/mp3, trims leading silence and
  evens out loudness between packs.
- [AudioEngine.cs](src/Thock/Audio/AudioEngine.cs): a 40 ms shared-mode WASAPI stream in
  the device's exact mix format. It follows default-device changes and recovers after sleep.
- [Installer.cs](src/Thock/Installer.cs): copies itself to the user profile, adds a Start
  menu shortcut and an `HKCU\…\Run` entry.

## Credits

The bundled sound packs in [packs/bundled](packs/bundled) come from the
[Mechvibes](https://github.com/hainguyents13/mechvibes) repository (MIT,
[license](packs/MECHVIBES-LICENSE)). Holy Panda and the full-travel packs originally come
from [tplai/kbsim](https://github.com/tplai/kbsim) (MIT, [license](packs/HOLY-PANDAS-LICENSE)).
Only the display names in each `config.json` were changed.

Thock's own code is under the [MIT license](LICENSE). The sound packs keep the licenses above.
