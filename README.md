# Blob

**Shake your mouse. Your shortcuts bubble out.**

Blob is a tiny Windows app that stays out of sight until you shake the mouse. Then a drop of frosted glass swells from your pointer and small circles bud out of it: your favourite apps, Wi-Fi, hotspot and more. Pick one, or click away, and it's gone.

![Blob opening in clear, blue and pink glass](docs/blob.gif)

## What it does

- **Opens where you already are.** Shake the mouse sideways or up and down, or press <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>Space</kbd>.
- **Your apps, one click away.** Choose up to six from your Start menu.
- **Your colour.** Clear glass, seven ready-made colours, or any colour you like. Icons stay readable on all of them.
- **Quick switches.** Wi-Fi, mobile hotspot (it shows the network name and password), Bluetooth and do not disturb.
- **Study mode.** One click silences notifications and starts a 25-minute timer.
- **Light.** No web engine inside: about 30 MB of memory, and next to no processor time while hidden. It also runs without a graphics chip.
- **Leaves you alone.** It ignores dragging, small wiggles, full-screen games and presentations.
- **Works from the keyboard.** Arrow keys to move, <kbd>Enter</kbd> to pick, <kbd>Esc</kbd> to close. It respects Windows' reduced motion and reduced transparency settings.

## Privacy

Blob has no account, no analytics and no server. To make real glass, it takes a picture of the small patch of screen it is about to cover. That picture stays in memory, is overwritten the next time you open Blob, and is never saved or sent.

## Build it

You need Windows 10 (2004) or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src
```

Two small test programs need no extra packages. `Shots` also saves pictures of the bubble, so you can see a design change without shaking anything.

```powershell
dotnet run --project tests/ShakeTests
dotnet run --project tests/Shots -- shots
```

## How it works

| File | Job |
|---|---|
| [`ShakeDetector.cs`](src/ShakeDetector.cs) | Tells a shake from ordinary movement |
| [`BubbleWindow.cs`](src/BubbleWindow.cs) | The see-through window: mouse, keyboard, screen readers |
| [`Scene.cs`](src/Scene.cs) | Where every drop is, moved by springs, and the colours |
| [`glass.hlsl`](src/ui/glass.hlsl) | The liquid glass itself, one small shader |
| [`GlassRenderer.cs`](src/GlassRenderer.cs) | Runs the shader with Direct3D 11 |
| [`Switches.cs`](src/Switches.cs) | Wi-Fi, Bluetooth, hotspot and do not disturb |
| [`Apps.cs`](src/Apps.cs) | Finds, launches and gets icons for your apps |

Do not disturb has no official Windows API, so Blob uses an undocumented one. If a Windows update breaks it, Blob opens the Settings page instead.

## Next

The bubble will change with what you point at: explain or read text aloud, copy words out of an image, convert a file. Ideas and pull requests are welcome.

## License

[MIT](LICENSE)
