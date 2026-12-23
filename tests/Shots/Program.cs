using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using BlobApp;

// dotnet run --project tests/Shots -- <folder> [scale] [software] [film]
var folder = Directory.CreateDirectory(args.Length > 0 ? args[0] : "shots").FullName;
var scale = args.Length > 1 ? float.Parse(args[1]) : 1.5f;
var size = (int)(Scene.WindowSize * scale);

Item Switch(string id, string name, string glyph, bool? on) => new() { Kind = ItemKind.Switch, Id = id, Name = name, Glyph = glyph, On = on, Missing = on is null };
Item App(string name) => new() { Kind = ItemKind.App, Id = name, Name = name };
List<Item> items =
[
    Switch("wifi", "Wi-Fi", "\uE701", true), Switch("hotspot", "Hotspot", "\uE88A", false), Switch("bt", "Bluetooth", "\uE702", false), Switch("moon", "Do not disturb", "\uE708", false),
    App("Browser"), App("Files"), App("Music"), App("Code"), App("Notes"), App("Writer"),
    new() { Kind = ItemKind.Study, Id = "study", Name = "Study mode", Glyph = "\uE945", On = false }, new() { Kind = ItemKind.Settings, Id = "settings", Name = "Customise", Glyph = "\uE710" },
];
Color[] looks = [Color.IndianRed, Color.Goldenrod, Color.MediumSeaGreen, Color.SteelBlue, Color.CornflowerBlue, Color.SlateBlue];
Bitmap Icon(string id)
{
    var b = new Bitmap(48, 48, PixelFormat.Format32bppPArgb);
    using var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias;
    using var brush = new SolidBrush(looks[Math.Abs(id[0] * 7 + id.Length) % looks.Length]);
    g.FillEllipse(brush, 3, 3, 42, 42); g.FillRectangle(Brushes.White, 15, 20, 18, 8);
    return b;
}

using var paper = new Bitmap(size, size, PixelFormat.Format32bppRgb);
using (var g = Graphics.FromImage(paper))
{
    using var sky = new LinearGradientBrush(new Rectangle(0, 0, size, size), Color.FromArgb(28, 44, 92), Color.FromArgb(232, 120, 96), 60f);
    g.FillRectangle(sky, 0, 0, size, size);
    using var words = new Font("Segoe UI", 15 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
    for (var y = 0; y < 14; y++) g.DrawString("The quick brown fox jumps over the lazy dog", words, y % 3 == 0 ? Brushes.Gold : Brushes.White, 10, y * 30 * scale);
}

var clock = Stopwatch.StartNew();
using var glass = new GlassRenderer(IntPtr.Zero, args.Contains("software"));
Console.WriteLine($"graphics ready in {clock.ElapsedMilliseconds} ms{(glass.Software ? " (software)" : "")}");
clock.Restart();
var sheet = Art.Icons(items, Icon, scale);
Console.WriteLine($"icons drawn in {clock.ElapsedMilliseconds} ms");
glass.SetArt(sheet.Pixels, sheet.Width, sheet.Height);
var frame = new float[GlassRenderer.FrameFloats];
var cardSize = Size.Empty;

void Backdrop()
{
    var bits = paper.LockBits(new(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
    glass.SetBackdrop(bits.Scan0, size, scale);
    paper.UnlockBits(bits);
}
Bitmap Shoot(Scene scene)
{
    scene.Fill(frame, size, Art.Cell(scale), cardSize);
    glass.Draw(frame);
    var over = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
    var bits = over.LockBits(new(0, 0, size, size), ImageLockMode.WriteOnly, over.PixelFormat);
    Marshal.Copy(glass.Read(), 0, bits.Scan0, size * size * 4);
    over.UnlockBits(bits);
    var full = new Bitmap(paper);
    using (over) using (var g = Graphics.FromImage(full)) g.DrawImageUnscaled(over, 0, 0);
    return full;
}
void Strip(string name, IEnumerable<Bitmap> shots)
{
    var all = shots.ToList();
    using var strip = new Bitmap(all.Sum(b => b.Width), size);
    using (var g = Graphics.FromImage(strip)) { var x = 0; foreach (var b in all) { g.DrawImageUnscaled(b, x, 0); x += b.Width; b.Dispose(); } }
    strip.Save(Path.Combine(folder, name + ".png"));
}

Backdrop();
IEnumerable<Bitmap> Opening()
{
    var scene = new Scene();
    scene.Start(new(210, 210), items, scale, false);
    var t = 0f;
    foreach (var at in new[] { .05f, .1f, .16f, .22f, .3f, .4f, .8f }) { while (t < at) { scene.Step(1 / 120f); t += 1 / 120f; } yield return Shoot(scene); }
}
Strip("opening", Opening());

IEnumerable<Bitmap> Colours()
{
    foreach (var c in new Color?[] { null, Color.FromArgb(47, 128, 237), Color.FromArgb(230, 72, 118), Color.FromArgb(34, 40, 56), Color.FromArgb(250, 214, 90) })
    {
        var scene = new Scene { Palette = Palette.For(c, false), Hover = 4 };
        scene.Start(new(210, 210), items, scale, true);
        scene.Hover = 3; scene.Step(1);
        yield return Shoot(scene);
    }
}
Strip("colours", Colours());

IEnumerable<Bitmap> Cards()
{
    var scene = new Scene();
    scene.Start(new(60, 400), items, scale, false);
    for (var i = 0; i < 100; i++) scene.Step(1 / 120f);
    yield return Shoot(scene);
    var card = Art.Card("Hotspot is on", "Network: LAPTOP 1234\nPassword: 5k7&<b>x", ["Done", "Copy password"], 0, false, scale);
    glass.SetCard(card.Sheet.Pixels, card.Sheet.Width, card.Sheet.Height);
    cardSize = new(card.Sheet.Width, card.Sheet.Height);
    scene.ShowCard(card.Height);
    foreach (var steps in new[] { 8, 10, 100 }) { for (var i = 0; i < steps; i++) scene.Step(1 / 120f); yield return Shoot(scene); }
    scene.Close();
    for (var i = 0; i < 8; i++) scene.Step(1 / 120f);
    yield return Shoot(scene);
}
Strip("cards", Cards());

{
    var scene = new Scene();
    var times = new List<double>();
    clock.Restart(); Backdrop(); glass.Read(); Console.WriteLine($"blur, including waiting for it: {clock.Elapsed.TotalMilliseconds:F1} ms");
    scene.Start(new(210, 210), items, scale, false);
    while (scene.Step(1 / 60f) && times.Count < 600)
    {
        clock.Restart();
        scene.Fill(frame, size, Art.Cell(scale), cardSize); glass.Draw(frame); glass.Read(); // Read waits until it is really drawn
        times.Add(clock.Elapsed.TotalMilliseconds);
    }
    times.Sort();
    Console.WriteLine($"one opening: {times.Count} frames, typical {times[times.Count / 2]:F1} ms, slowest {times[^1]:F1} ms (a 60 Hz screen allows 16.7)");
}

if (args.Contains("film")) // every frame of an opening and closing in three colours, for the README
{
    var n = 0;
    foreach (var c in new Color?[] { null, Color.FromArgb(47, 128, 237), Color.FromArgb(230, 72, 118) })
    {
        var scene = new Scene { Palette = Palette.For(c, false) };
        scene.Start(new(210, 210), items, scale, false);
        for (var t = 0; t < 54; t++)
        {
            if (t == 26) scene.Hover = 4;
            if (t == 34) scene.Hover = 5;
            if (t == 46) scene.Close();
            scene.Step(1 / 30f);
            using var shot = Shoot(scene);
            shot.Save(Path.Combine(folder, $"film-{n++:D3}.png"));
        }
    }
}

// ---------- checks that need no eyes ----------
var failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}"); if (!ok) failed++; }
float Run(Scene s, float limit = 5) { var t = 0f; while (s.Step(1 / 60f) && t < limit) t += 1 / 60f; return t; }

{
    var s = new Scene(); s.Start(new(210, 210), items, scale, false);
    Check("opening comes to rest within 1.2 seconds", Run(s) < 1.2f);
    Check("every circle can be pointed at", Enumerable.Range(0, items.Count).All(i => s.HitTest(s.ItemCentre(i)) == i));
    Check("the middle is the middle, outside is nothing", s.HitTest(s.Centre) == -1 && s.HitTest(new(3, 3)) is null);
    s.Close();
    Check("closing takes under 0.6 seconds", Run(s) < .6f);
}
{
    var ok = true;
    foreach (var x in new[] { 0f, 210, 420 }) foreach (var y in new[] { 0f, 210, 420 }) foreach (var n in new[] { 6, 12 })
    {
        var s = new Scene(); s.Start(new(x, y), items.Take(n).ToList(), scale, false); Run(s);
        ok &= Enumerable.Range(0, n).All(i => { var c = s.ItemCentre(i); return c.X > 20 && c.Y > 20 && c.X < 400 && c.Y < 400; });
    }
    Check("opened in any corner, all circles stay in the window", ok);
}
{
    var ok = true;
    for (var stop = 1; stop < 60; stop += 3)
    {
        var s = new Scene(); s.Start(new(210, 210), items, scale, false);
        for (var i = 0; i < stop; i++) s.Step(1 / 60f);
        if (stop % 2 == 0) { s.ShowCard(150); for (var i = 0; i < 5; i++) s.Step(1 / 60f); }
        s.Close(); ok &= Run(s) < 1;
        s.Fill(frame, size, Art.Cell(scale), cardSize); ok &= frame[3] == 0 && frame.All(float.IsFinite);
    }
    Check("closed at any moment, it always finishes and leaves nothing", ok);
}
{
    var s = new Scene(); s.Start(new(210, 210), items, scale, true);
    Check("with Windows' animations off it opens in one step", !s.Step(1 / 60f) && s.HitTest(s.ItemCentre(5)) == 5);
}
{
    var worst = 99.0; var onWorst = 99.0;
    for (var r = 0; r < 256; r += 51) for (var g = 0; g < 256; g += 51) for (var b = 0; b < 256; b += 51)
    {
        var c = Color.FromArgb(r, g, b); var p = Palette.For(c, false);
        worst = Math.Min(worst, Palette.Contrast(p.Item.Fill, p.Item.Ink));
        onWorst = Math.Min(onWorst, Palette.Contrast(p.On.Fill, p.Item.Fill));
    }
    Check($"icons are readable on all 216 colours tried (worst {worst:F1}, needs 3)", worst >= 3);
    Check($"switches that are on stand out on all of them (worst {onWorst:F1}, needs 1.8)", onWorst >= 1.8);
}
Console.WriteLine(failed == 0 ? "All good." : $"{failed} failed.");
return failed;
