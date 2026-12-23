using BlobApp;

var failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}"); if (!ok) failed++; }

// Feeds a path of points, one every stepMs, and returns where a shake was seen.
Point? Feed(IEnumerable<(double X, double Y)> path, int stepMs = 8, double scale = 1)
{
    var d = new ShakeDetector();
    long t = 1000;
    Point? hit = null;
    foreach (var (x, y) in path) { hit ??= d.Track((int)x, (int)y, t, scale); t += stepMs; }
    return hit;
}

// A sine-like back and forth: amp each side of the middle, `period` samples per full swing.
IEnumerable<(double, double)> Wave(double cx, double cy, double amp, int period, int samples, bool vertical = false, double wobble = 0) =>
    Enumerable.Range(0, samples).Select(i =>
    {
        var v = amp * Math.Sin(2 * Math.PI * i / period) + (i % 2 == 0 ? wobble : -wobble);
        return vertical ? (cx, cy + v) : (cx + v, cy);
    });

bool Near(Point? p, int x, int y, int within) => p is { } q && Math.Abs(q.X - x) <= within && Math.Abs(q.Y - y) <= within;

Check("sideways shake opens in its middle", Near(Feed(Wave(500, 300, 60, 25, 120)), 500, 300, 15));
Check("up and down shake opens in its middle", Near(Feed(Wave(500, 300, 60, 25, 120, vertical: true)), 500, 300, 15));
Check("shaky hand still counts", Near(Feed(Wave(500, 300, 60, 25, 120, wobble: 4)), 500, 300, 20));
Check("small wiggle is ignored", Feed(Wave(500, 300, 15, 25, 400)) is null);
Check("slow back and forth is ignored", Feed(Wave(500, 300, 200, 120, 600)) is null);
Check("straight move is ignored", Feed(Enumerable.Range(0, 300).Select(i => (i * 6.0, 300 + i * 0.5))) is null);
Check("one overshoot and correction is ignored", Feed(Enumerable.Range(0, 80).Select(i => (i < 50 ? i * 12.0 : i < 65 ? 600 - (i - 50) * 6 : 510 + (i - 65) * 3, 300.0))) is null);
Check("circles drawn slowly are ignored", Feed(Enumerable.Range(0, 500).Select(i => (500 + 90 * Math.Cos(i / 22.0), 300 + 90 * Math.Sin(i / 22.0)))) is null);
Check("at 150% scaling the same hand movement is needed", Feed(Wave(500, 300, 28, 25, 200), scale: 1.5) is null && Feed(Wave(500, 300, 90, 25, 200), scale: 1.5) is not null);

Console.WriteLine(failed == 0 ? "All good." : $"{failed} failed.");
return failed;
