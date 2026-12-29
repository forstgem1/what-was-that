<div align="center">

<img src="docs/icon.svg" width="96" alt="">

# What Was That?

**A window flashed. Something beeped. Your game got minimized.**<br>
Press `Ctrl+Alt+W` and find out who did it.

English · [Русский](README.ru.md)

<img src="docs/screenshot-en.png" width="560" alt="The app says that Command Prompt flashed for 1.1 seconds, took focus from Google Chrome and was started by a scheduled task">

Made by [**Iluvra**](https://iluvra.com/en), apps that make the Windows 11 desktop nicer to look at.

</div>

## What it catches

| It happened | What you see |
|---|---|
| A console window flashed and vanished | Which program it was, how long it lasted and what started it |
| Something stole focus | Who jumped to the front and which window it interrupted |
| Something made a sound | Which program it was and for how long |
| It keeps coming back on a schedule | The name of the scheduled task and a button to disable it |

You don't have to start recording in advance. The app keeps the last 10 minutes in memory and puts the most suspicious event on top. Things you did yourself are hidden unless you ask for them.

## Install

1. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if you don't have it.
2. Download the zip from [Releases](../../releases), unpack it and run `WhatWasThat.exe`.
3. Click **Try it** to see it catch a real flashing window.

It was built and tested on 64-bit Windows 11. The program is not code-signed yet, so Windows SmartScreen may warn you on first launch. It doesn't need administrator rights and doesn't add itself to startup.

If `Ctrl+Alt+W` is taken, it uses `Ctrl+Alt+Q` or `Ctrl+Alt+Z`. The current one is shown in the window.

## Privacy

- No network code, telemetry or accounts. The only link opens in your browser when you click it.
- Events live in memory only and are gone after 10 minutes or when you exit.
- Audio is never captured. The app reads the same per-program volume meters as the Windows mixer.
- To tell your actions from a program's, it checks *when* mouse buttons and a few keys such as Alt and Enter were last pressed. It doesn't store which key it was.

## Known limits

- "You did it" versus "it did it by itself" is an educated guess and can be wrong.
- Windows doesn't say which program asked for a system sound, so you only get a hint.
- A window that disappears almost instantly can slip through.
- Some tasks can only be disabled with administrator rights.

Did it blame the wrong program? [Open an issue](../../issues/new/choose), those reports help the most.

## More from Iluvra

What Was That? is free and open source. We also make paid apps for Windows 11, as a one-time purchase with no subscription:

| [Iluvrabar](https://iluvra.com/en) | [OrbitUi](https://iluvra.com/en) | [Live wallpapers](https://iluvra.com/en) |
|:---:|:---:|:---:|
| <img src="docs/iluvra/iluvrabar.gif" width="200" alt="Floating taskbar"> | <img src="docs/iluvra/orbitui.gif" width="200" alt="Ring of actions around the cursor"> | <img src="docs/iluvra/wallpaper.gif" width="200" alt="Black hole wallpaper"> |
| A taskbar that floats above your desktop, in 27 styles | A ring of actions right at your cursor | A black hole behind your desktop icons |

<div align="center">

### [See them in motion at iluvra.com →](https://iluvra.com/en)

</div>

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build src -c Release -o build
```

| File | What it does |
|---|---|
| `WindowWatch.cs` | Windows and focus (`SetWinEventHook`), and whether you caused the change |
| `Processes.cs` | Who started whom, including programs hosted by Windows Terminal |
| `Scheduler.cs` | Finds the scheduled task and disables it |
| `SoundWatch.cs` | Per-program volume meters (WASAPI) |
| `Journal.cs` | The last 10 minutes of events, in memory |
| `L.cs` | Russian and English text |

For debugging, `WhatWasThat.exe --lang en --log events.txt --shot window.png 20` logs events for 20 seconds, saves a picture of the window and exits.

## License

The code is under the [MIT License](LICENSE). The Geologica font is under the [SIL Open Font License](src/fonts/OFL.txt). The Iluvra name and logo and the images in `docs/iluvra` are not covered by the MIT License.
