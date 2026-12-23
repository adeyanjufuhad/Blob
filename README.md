<div align="center">

<img src="docs/logo.svg" width="150" alt="Blob logo: a blue drop of glass with a small yellow drop budding off it">

# Blob

**Shake your mouse. Your shortcuts bubble out.**

[![Latest version](https://img.shields.io/github/v/release/adeyanjufuhad/Blob?label=version&color=2f80ed)](https://github.com/adeyanjufuhad/Blob/releases/latest)
[![Build](https://github.com/adeyanjufuhad/Blob/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/adeyanjufuhad/Blob/actions/workflows/build.yml)
[![Downloads](https://img.shields.io/github/downloads/adeyanjufuhad/Blob/total?color=2fbf8f)](https://github.com/adeyanjufuhad/Blob/releases)
[![MIT license](https://img.shields.io/github/license/adeyanjufuhad/Blob?color=ffc93c)](LICENSE)

[Get it](#get-it) &nbsp; [Use it](#use-it) &nbsp; [Make it yours](#make-it-yours) &nbsp; [Privacy](#privacy) &nbsp; [Questions](#questions) &nbsp; [How it works](#how-it-works) &nbsp; [Contribute](#contribute)

<img src="docs/blob.gif" width="480" alt="A mouse pointer shakes, a drop of glass swells out of it, small circles bud off into a ring, and one is clicked. Shown in clear, blue and pink.">

</div>

Blob is a small Windows app that stays completely out of sight until you shake the mouse. Then a drop of liquid glass swells out of your pointer, and little circles pull away from it: your favourite apps, Wi-Fi, hotspot and more. Pick one, or click anywhere else, and it's gone.

Your shortcuts come to your pointer, so your pointer never has to travel to them.

## Why you might like it

- **It's always where you are.** No corner to aim for and no dock taking up space.
- **It's real glass.** Blob blurs and bends whatever is behind it, and the drops stretch and snap apart like liquid.
- **It's light.** About 35 MB of memory, and next to no processor time while hidden.
- **It knows when to stay away.** Dragging, small wiggles, full-screen games and presentations don't set it off.
- **It's private.** No account, no tracking, no server.
- **It's free and open source.**

## Get it

| Download | Size | |
|---|---|---|
| **[Blob.exe](https://github.com/adeyanjufuhad/Blob/releases/latest/download/Blob.exe)** | 140 MB | Open it and shake your mouse |
| **[Blob.zip](https://github.com/adeyanjufuhad/Blob/releases/latest/download/Blob.zip)** | 54 MB | The same file, for slower connections. Unzip it first |

There is nothing to install. The file is large because it carries its own copy of .NET, so you don't need to have it.

> [!NOTE]
> **Windows may warn you the first time.** Blob isn't signed yet, so Windows may say it doesn't recognise it. Choose **More info**, then **Run anyway**. If you'd like to check first, GitHub [builds the file in the open](.github/workflows/build.yml) from the code on this page, and every release lists its SHA-256.

**You need** 64-bit Windows 10 (version 2004) or later. Blob is made and tested on Windows 11. It should work on Windows 10 too, but nobody has confirmed that yet, so [tell us](https://github.com/adeyanjufuhad/Blob/issues) if you try.

## Use it

| To do this | Do that |
|---|---|
| Open Blob | Shake the mouse, sideways or up and down |
| Open it from the keyboard | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd> |
| Pick something | Click a circle, or use the arrow keys and <kbd>Enter</kbd> |
| See what a circle does | Point at it. Its name appears in the middle |
| Close it | Click anywhere else, click the middle, or press <kbd>Esc</kbd> |
| Find the menu | Right-click the blob near the clock |

### The circles

| Circle | What it does |
|---|---|
| **Your apps** | Opens one of up to six favourites from your Start menu |
| **Wi-Fi** | Turns Wi-Fi on or off |
| **Hotspot** | Shares your internet, then shows the network name and password, with a button to copy it |
| **Bluetooth** | Turns Bluetooth on or off |
| **Do not disturb** | Silences notifications |
| **Study mode** | Silences notifications and starts a 25-minute timer, then tells you when to take a break |
| **Customise** | Changes the colour and your apps |

A switch that is on is lit up. A faded one isn't available on your PC.

<div align="center">
<img src="docs/hotspot.png" width="380" alt="A glass card reading Hotspot is on, with the network name, password, and buttons for Done and Copy password">
</div>

## Make it yours

Press the **+** circle, or right-click the blob near the clock and choose **Customise**. Changes apply straight away.

<div align="center">
<img src="docs/colours.png" width="760" alt="Blob in eight looks: clear glass, blue, violet, pink, coral, yellow, green and near-black">
</div>

- **Colour.** Clear glass, seven ready-made colours, or any colour at all. Icons turn light or dark by themselves so they stay readable. **Show me** opens Blob so you can see it.
- **Favourite apps.** Tick up to six. Type to search.

<div align="center">
<img src="docs/settings.png" width="340" alt="The Customise window, with a row of colours and a searchable list of apps">
</div>

The menu near the clock has two more options: **Start with Windows** (off unless you turn it on) and **Ignore shaking**, which leaves only the keyboard shortcut.

## Accessibility

- Every circle can be reached and pressed from the keyboard.
- Circles have a larger clickable area than they appear to.
- Circles report their name and state to screen readers. This is new and hasn't been tested by people who use one every day. [Your feedback](https://github.com/adeyanjufuhad/Blob/issues) would really help.
- If **Animation effects** are off in Windows, Blob opens without motion.
- If **Transparency effects** are off, or a contrast theme is on, Blob uses solid colours.

## Privacy

Blob has no account, no analytics and no server, and it never connects to the internet itself.

To make real glass, it takes a picture of the small patch of screen it is about to cover. That picture stays in memory and is overwritten the next time you open Blob. It is never saved or sent.

Blob saves one small file, `%LOCALAPPDATA%\Blob\settings.json`, with your colour and favourite apps.

## Questions

<details>
<summary><b>It opens when I don't want it to, or it won't open at all</b></summary>
<br>

A shake is four quick changes of direction within 0.8 seconds, each at least 40 pixels wide (more on scaled-up screens). Smaller, slower or fewer movements are ignored.

If it still opens by accident, choose **Ignore shaking** from the menu near the clock and use <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd>. If it won't open, check that **Ignore shaking** isn't ticked and that no full-screen game or presentation is running.
</details>

<details>
<summary><b>Can I open it with a mouse button, a macro or another launcher?</b></summary>
<br>

Yes. While Blob is running, starting `Blob.exe` again opens the bubble. Point any button or launcher at that file.
</details>

<details>
<summary><b>The hotspot won't turn on</b></summary>
<br>

You need to be online first, because the hotspot shares that connection. If Windows refuses, Blob tells you the reason it gave.
</details>

<details>
<summary><b>Do not disturb opens Settings instead of switching</b></summary>
<br>

Windows has no official way for apps to change do not disturb, so Blob uses an undocumented one. If a Windows update breaks it, Blob opens the right Settings page for you instead.
</details>

<details>
<summary><b>Will it run on an old or slow PC?</b></summary>
<br>

It should. Blob needs very little from the graphics chip, and can draw without one. In a test on an ordinary laptop using only its processor, a frame typically took 12 ms at normal screen scaling and 24 ms at 150%. That is about 60 and 40 frames a second.
</details>

<details>
<summary><b>How do I remove it?</b></summary>
<br>

Untick **Start with Windows** in the menu near the clock, choose **Quit Blob**, then delete the file. To remove your settings too, delete the `%LOCALAPPDATA%\Blob` folder.
</details>

<details>
<summary><b>Is there a Mac or Linux version?</b></summary>
<br>

No. Blob is built directly on Windows' own graphics and settings.
</details>

## How it works

1. **Listen.** Blob watches how the mouse moves and waits for a shake.
2. **Look.** It takes a picture of the patch of screen underneath and blurs it once.
3. **Move.** Springs push the drops out into a ring.
4. **Draw.** For every frame, a shader bends, tints and lights the glass, until everything is still.

What makes it feel the way it does:

- **The glass is one small shader.** It treats every circle as a soft shape and melts nearby ones together. That is where the liquid necks come from. Each edge then bends the blurred picture behind it, like a thick lens.
- **Everything rides on springs.** Close Blob halfway through opening and it simply turns around, with no jump.
- **It sleeps while it's hidden.** Drawing has its own thread, which only wakes when something moves.
- **No web engine.** The first version drew its bubble with a built-in browser. Going straight to Direct3D cut memory from 212 MB to about 35 MB, and the first opening from 366 ms to about 50 ms.

| File | Job |
|---|---|
| [`ShakeDetector.cs`](src/ShakeDetector.cs) | Tells a shake from ordinary movement |
| [`BubbleWindow.cs`](src/BubbleWindow.cs) | The see-through window: mouse, keyboard, screen readers |
| [`Scene.cs`](src/Scene.cs) | Where every drop is, the springs, and the colours |
| [`glass.hlsl`](src/ui/glass.hlsl) | The liquid glass itself |
| [`GlassRenderer.cs`](src/GlassRenderer.cs) | Runs the shader with Direct3D 11 |
| [`Art.cs`](src/Art.cs) | Draws the icons, names and cards |
| [`Switches.cs`](src/Switches.cs) | Wi-Fi, Bluetooth, hotspot and do not disturb |
| [`Apps.cs`](src/Apps.cs) | Finds, opens and gets icons for your apps |
| [`SettingsWindow.cs`](src/SettingsWindow.cs) | The Customise window |

## Build it yourself

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/adeyanjufuhad/Blob
cd Blob
dotnet run --project src
```

Two small test programs need no extra packages:

```powershell
dotnet run --project tests/ShakeTests
dotnet run --project tests/Shots -- shots
```

The first checks that shakes are recognised and ordinary movement isn't. The second checks motion, layout and readable colours, and saves pictures of the bubble to a `shots` folder, so you can see a design change without shaking anything.

## What's next

The big idea is a bubble that changes with what you point at:

- [ ] Text: explain it, or read it aloud
- [ ] Images: copy the words out of them
- [ ] Files: convert or shrink them

And some smaller things:

- [ ] A signed download, so Windows doesn't warn about it
- [ ] Shake sensitivity you can adjust

## Contribute

Ideas, bug reports and code are all welcome, and first-timers are too.

- **Found a bug or have an idea?** [Open an issue](https://github.com/adeyanjufuhad/Blob/issues/new). For bugs, include your Windows version and what you were doing.
- **Want to write code?** Fork the project, make your change on a branch, run both test programs, and open a pull request. If it changes how Blob looks, add a picture from `Shots`.
- **Just like it?** A star helps other people find it.

## License

[MIT](LICENSE). Use it, change it and share it.
