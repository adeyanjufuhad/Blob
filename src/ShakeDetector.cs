namespace BlobApp;

/// <summary>
/// Decides whether pointer movement is a shake: four direction changes, each a swing of at least
/// <see cref="Swing"/> logical pixels, within <see cref="WindowMs"/>. Sideways or up and down both count.
/// Small wobbles are ignored. The result is the middle of the shake, not where it happened to end.
/// </summary>
public sealed class ShakeDetector
{
    public const double Swing = 40;
    public const int WindowMs = 800;
    public const int Turns = 4;

    private readonly Axis _x = new(), _y = new();

    /// <param name="scale">Physical pixels per logical pixel (1.5 at 150% scaling).</param>
    public Point? Track(int x, int y, long nowMs, double scale)
    {
        var swing = Swing * scale;
        if (_x.Track(x, y, nowMs, swing) is var (mid, off)) { Reset(); return new Point(mid, off); }
        if (_y.Track(y, x, nowMs, swing) is var (midY, offX)) { Reset(); return new Point(offX, midY); }
        return null;
    }

    public void Reset() { _x.Reset(); _y.Reset(); }

    private sealed class Axis
    {
        private readonly List<(long T, int V, int Off)> _turns = [];
        private int? _far;
        private int _dir;

        public void Reset() { _turns.Clear(); _far = null; _dir = 0; }

        public (int Mid, int Off)? Track(int v, int off, long now, double swing)
        {
            if (_far is not int far) { _far = v; return null; }
            var move = v - far;
            if (_dir == 0)
            {
                if (Math.Abs(move) >= swing) { _dir = Math.Sign(move); _far = v; }
                return null;
            }
            if (move * _dir > 0) { _far = v; return null; }   // still going the same way
            if (Math.Abs(move) < swing) return null;           // a wobble, not a turn

            _turns.Add((now, far, off));
            _dir = -_dir;
            _far = v;
            _turns.RemoveAll(t => now - t.T >= WindowMs);
            if (_turns.Count < Turns) return null;
            return ((int)_turns.Average(t => t.V), (int)_turns.Average(t => t.Off));
        }
    }
}
