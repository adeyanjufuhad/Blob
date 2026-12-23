# Blob

**Shake your mouse. Your shortcuts bubble out.**

Blob is a tiny Windows app that stays out of sight until you shake the mouse. Then a drop of frosted glass swells from your pointer and small circles bud out of it: your favourite apps, Wi-Fi, hotspot and more. Pick one, or click away, and it's gone.

<!-- Put a short screen recording here before publishing: docs/blob.gif -->

## What it does

- **Opens where you already are.** Shake the mouse sideways or up and down, or press <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>Space</kbd>.
- **Your apps, one click away.** Choose up to six from your Start menu.
- **Quick switches.** Wi-Fi, mobile hotspot (it shows the network name and password), Bluetooth and do not disturb.
- **Study mode.** One click silences notifications and starts a 25-minute timer.
- **Leaves you alone.** It ignores dragging, small wiggles, full-screen games and presentations.
- **Works from the keyboard.** Arrow keys to move, <kbd>Enter</kbd> to pick, <kbd>Esc</kbd> to close. It respects Windows' reduced motion and reduced transparency settings.

## Privacy

Blob has no account, no analytics and no server. To make real glass, it takes a picture of the small patch of screen it is about to cover. That picture stays in memory and is dropped as soon as the bubble is drawn. It is never saved or sent.

## Build it

You need Windows 10 (2004) or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src
```

## How it works

| File | Job |
|---|---|
| [`ShakeDetector.cs`](src/ShakeDetector.cs) | Tells a shake from ordinary movement |
| [`BubbleWindow.cs`](src/BubbleWindow.cs) | The invisible window that appears over your screen |
| [`Switches.cs`](src/Switches.cs) | Wi-Fi, Bluetooth, hotspot and do not disturb |
| [`Apps.cs`](src/Apps.cs) | Finds, launches and draws icons for your apps |
| [`ui/index.html`](src/ui/index.html) | The glass, the motion and the circles |

Do not disturb has no official Windows API, so Blob uses an undocumented one. If a Windows update breaks it, Blob opens the Settings page instead.

## Next

The bubble will change with what you point at: explain or read text aloud, copy words out of an image, convert a file. Ideas and pull requests are welcome.

## License

[MIT](LICENSE)
