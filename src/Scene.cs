namespace BlobApp;

internal enum ItemKind { Switch, App, Study, Settings }

/// <summary>One circle.</summary>
internal sealed class Item
{
    public required ItemKind Kind { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Glyph { get; init; }
    /// <summary>Null when it isn't a switch, or this PC doesn't have it.</summary>
    public bool? On { get; set; }
    public bool Missing { get; set; }
    public bool Busy { get; set; }
}

/// <summary>
/// Where every piece of the bubble is and where it is heading. Everything rides on springs, so any
/// change (closing halfway through opening, a circle turning into a card) carries on from wherever
/// things happen to be. Pure numbers in logical pixels: no window, no graphics.
/// </summary>
internal sealed class Scene
{
    public const int WindowSize = 420;
    public const float CoreRadius = 32, ItemRadius = 19, CardWidth = 280, CardCorner = 24;
    private const float Reach = 7;           // circles are small to look at but easy to hit
    private const float SwellSeconds = .13f;  // how long the big blob keeps growing before it lets go

    private struct Spring
    {
        public float At, Speed;
        public void Step(float to, float stiffness, float damping, float dt)
        {
            Speed += (stiffness * stiffness * (to - At) - 2 * damping * stiffness * Speed) * dt;
            At += Speed * dt;
        }
        public readonly bool Resting(float to) => Math.Abs(to - At) < .02f && Math.Abs(Speed) < .3f;
    }

    private sealed class Piece { public Spring Out, Size, Zoom, Ink; public float Dx, Dy, Wait; }

    private readonly Piece[] _pieces = [.. Enumerable.Range(0, GlassRenderer.MaxShapes - 1).Select(_ => new Piece())];
    private Spring _coreW, _coreH, _x, _y, _cardInk;
    private float _toX, _toY, _age, _cardHeight, _scale = 1;
    private bool _calm;

    public IReadOnlyList<Item> Items { get; private set; } = [];
    public Palette Palette { get; set; } = Palette.For(null, false);
    public bool Open { get; private set; }
    public bool Card { get; private set; }
    public int Hover { get; set; } = -1;
    public int Pressed { get; set; } = -1;
    /// <summary>Early on, pieces fly past the pointer. That must not count as pointing at them.</summary>
    public bool Ready => Open && _age > .26f;
    public PointF Centre => new(_x.At, _y.At);
    public float Radius => Math.Max(84, Items.Count * 8.7f);

    public void Start(PointF from, IReadOnlyList<Item> items, float scale, bool calm)
    {
        Items = items; _scale = scale; _calm = calm; _age = 0;
        Open = true; Card = false; Hover = Pressed = -1;
        _coreW = _coreH = _cardInk = default;
        _x = new() { At = from.X }; _y = new() { At = from.Y };
        var edge = Math.Min(Radius + 40, WindowSize / 2f);
        _toX = Snap(Math.Clamp(from.X, edge, WindowSize - edge));
        _toY = Snap(Math.Clamp(from.Y, edge, WindowSize - edge));
        for (var i = 0; i < items.Count; i++)
        {
            var angle = -Math.PI / 2 + (i - 1.5) * 2 * Math.PI / items.Count; // the four switches sit on top
            var p = _pieces[i];
            (p.Out, p.Ink, p.Size, p.Zoom) = (default, default, default, new() { At = 1 });
            p.Dx = Snap((float)Math.Cos(angle) * Radius);
            p.Dy = Snap((float)Math.Sin(angle) * Radius);
            p.Wait = .11f + i * .012f;
        }
        if (calm) Settle();
    }

    /// <summary>The circles flow back and the core grows into a card.</summary>
    public void ShowCard(float height)
    {
        Card = true; Hover = Pressed = -1; _cardHeight = height;
        _toX = Snap(Math.Clamp(_toX, CardWidth / 2 + 24, WindowSize - CardWidth / 2 - 24));
        _toY = Snap(Math.Clamp(_toY, Math.Min(height / 2 + 24, WindowSize / 2f), Math.Max(WindowSize - height / 2 - 24, WindowSize / 2f)));
        if (_calm) Settle();
    }

    public void Close() { Open = false; Hover = Pressed = -1; if (_calm) Settle(); }

    private float Snap(float v) => MathF.Round(v * _scale) / _scale; // so icons land on whole pixels and stay sharp

    private bool Ring => Open && !Card;

    private (float W, float H) CoreGoal() =>
        !Open ? (0, 0) : Card ? (CardWidth / 2, _cardHeight / 2) : _age < SwellSeconds ? (CoreRadius * 2.35f, CoreRadius * 2.05f) : (CoreRadius, CoreRadius);

    /// <summary>Moves time forward. Returns true while anything still needs drawing.</summary>
    public bool Step(float seconds)
    {
        const float slice = 1 / 240f; // small fixed steps keep the springs identical on slow and fast screens
        for (var left = Math.Min(seconds, .05f); left > 0; left -= slice) Advance(Math.Min(slice, left));
        return !Resting();
    }

    private void Advance(float dt)
    {
        _age += dt;
        var (w, h) = CoreGoal();
        var (speed, damping) = Open ? (_age < SwellSeconds ? 26f : 23f, Card ? .8f : .52f) : (34f, 1f);
        _coreW.Step(w, speed, damping, dt);
        _coreH.Step(h, speed * (Ring ? 1.08f : 1), damping, dt); // slightly out of step, so it wobbles like a drop
        _x.Step(_toX, 17, .85f, dt);
        _y.Step(_toY, 17, .85f, dt);
        _cardInk.Step(Card && Open && _coreW.At > CardWidth * .43f ? 1 : 0, 26, 1, dt);
        for (var i = 0; i < Items.Count; i++)
        {
            var p = _pieces[i];
            var on = Ring && _age >= p.Wait;
            p.Out.Step(on ? 1 : 0, Ring ? 18 : 30, Ring ? .56f : 1, dt);
            p.Size.Step(on ? 1 : 0, Ring ? 24 : 30, Ring ? .7f : 1, dt);
            p.Ink.Step(on && p.Out.At > .55f ? 1 : 0, Ring ? 26 : 60, 1, dt);
            p.Zoom.Step(Pressed == i ? .94f : Hover == i ? 1.1f : 1, 40, .8f, dt);
        }
    }

    private bool Resting()
    {
        var (w, h) = CoreGoal();
        if (Ring && _age < 1) return false;
        if (!_coreW.Resting(w) || !_coreH.Resting(h) || !_x.Resting(_toX) || !_y.Resting(_toY) || !_cardInk.Resting(Card && Open ? 1 : 0)) return false;
        for (var i = 0; i < Items.Count; i++)
        {
            var p = _pieces[i];
            float goal = Ring ? 1 : 0;
            // Out is a fraction of the ring's radius, so it has to be much closer to be still on screen.
            if (Math.Abs(p.Out.At - goal) > .001f || Math.Abs(p.Out.Speed) > .01f || !p.Ink.Resting(goal) || !p.Size.Resting(goal)) return false;
            if (!p.Zoom.Resting(Pressed == i ? .94f : Hover == i ? 1.1f : 1) || (Ring && Items[i].Busy)) return false;
        }
        Settle();
        return true;
    }

    /// <summary>Puts everything exactly where it was heading. Also used instead of motion when Windows' animations are off.</summary>
    private void Settle()
    {
        if (_calm && Open) _age = 1;
        var (w, h) = CoreGoal();
        _coreW = new() { At = w }; _coreH = new() { At = h };
        _x = new() { At = _toX }; _y = new() { At = _toY };
        _cardInk = new() { At = Card && Open ? 1 : 0 };
        for (var i = 0; i < Items.Count; i++)
        {
            var p = _pieces[i];
            p.Out = p.Size = p.Ink = new() { At = Ring ? 1 : 0 };
            p.Zoom = new() { At = Pressed == i ? .94f : Hover == i ? 1.1f : 1 };
        }
    }

    /// <summary>Index of the circle at a point, -1 for the middle, null for neither.</summary>
    public int? HitTest(PointF at)
    {
        if (!Ring) return null;
        float dx = at.X - _x.At, dy = at.Y - _y.At, best = ItemRadius + Reach;
        int? hit = null;
        for (var i = 0; i < Items.Count; i++)
        {
            var p = _pieces[i];
            var d = MathF.Sqrt(MathF.Pow(dx - p.Dx * p.Out.At, 2) + MathF.Pow(dy - p.Dy * p.Out.At, 2));
            if (d < best) { best = d; hit = i; }
        }
        return hit ?? (MathF.Sqrt(dx * dx + dy * dy) < CoreRadius ? -1 : null);
    }

    public bool InCard(PointF at) => Card && Math.Abs(at.X - _x.At) <= CardWidth / 2 && Math.Abs(at.Y - _y.At) <= _cardHeight / 2;

    public PointF ItemCentre(int i) => new(_toX + _pieces[i].Dx, _toY + _pieces[i].Dy);

    /// <summary>Writes the numbers the shader needs. The layout matches the Frame block in glass.hlsl.</summary>
    public void Fill(Span<float> f, int pixels, float cell, Size card)
    {
        f.Clear();
        var s = _scale;
        var pull = 0f; // circles only stick to each other while they are on their way out or in
        for (var i = 0; i < Items.Count; i++) pull = Math.Max(pull, 1 - _pieces[i].Out.At);
        f[0] = f[1] = pixels; f[2] = s; f[3] = _coreW.At > .5f || pull < 1 ? Items.Count + 1 : 0;
        f[4] = Math.Clamp(pull * 1.6f, 0, 1) * 20 * s; f[5] = cell; f[6] = Items.Count + 1; f[7] = 1;
        f[8] = card.Width; f[9] = card.Height; f[10] = Math.Clamp(_cardInk.At, 0, 1);

        float w = Math.Max(0, _coreW.At), h = Math.Max(0, _coreH.At), min = Math.Min(w, h), x = _x.At * s, y = _y.At * s;
        var toCard = Math.Clamp((w - CoreRadius * 2.4f) / (CardWidth / 2 - CoreRadius * 2.4f), 0, 1);
        var round = Card || toCard > 0 ? min + (Math.Min(min, CardCorner) - min) * toCard : min;
        // As a drop the core is a stretched circle; as a card it is a rounded box.
        var drop = !Card && toCard <= 0;
        var labels = Math.Clamp((_age - .3f) * 7, 0, 1) * (Ring ? 1 : 0);
        var core = f[GlassRenderer.HeaderFloats..];
        Put(core, x, y, (drop ? min : w) * s, (drop ? min : h) * s, round * s, drop && min > 0 ? w / min : 1, drop && min > 0 ? h / min : 1,
            Items.Count + 1 + (Hover >= 0 && Hover < Items.Count ? Hover : Items.Count), Card ? Palette.Panel : Palette.Core, labels, false, 1);

        for (var i = 0; i < Items.Count; i++)
        {
            var p = _pieces[i];
            var item = Items[i];
            var grown = Math.Max(0, p.Size.At) * p.Zoom.At;
            var ink = Math.Clamp(p.Ink.At, 0, 1) * (item.Missing ? .35f : item.Busy ? .55f + .45f * MathF.Cos(_age * 9) : 1);
            var tone = item.On == true ? Palette.On : item.Kind == ItemKind.App ? Palette.App : Palette.Item;
            if (Hover == i) tone = tone with { Strength = Math.Min(1, tone.Strength + .16f) };
            Put(f[(GlassRenderer.HeaderFloats + (i + 1) * GlassRenderer.ShapeFloats)..], x + p.Dx * p.Out.At * s, y + p.Dy * p.Out.At * s,
                ItemRadius * grown * s, ItemRadius * grown * s, ItemRadius * grown * s, 1, 1, i, tone, ink, item.Glyph is null, p.Zoom.At);
        }
    }

    private static void Put(Span<float> f, float x, float y, float hw, float hh, float corner, float sx, float sy, float cell, Tone tone, float ink, bool ownColours, float zoom)
    {
        f[0] = x; f[1] = y; f[2] = hw; f[3] = hh;
        f[4] = corner; f[5] = sx; f[6] = sy; f[7] = cell;
        f[8] = tone.Fill.R / 255f; f[9] = tone.Fill.G / 255f; f[10] = tone.Fill.B / 255f; f[11] = tone.Strength;
        f[12] = tone.Ink.R / 255f; f[13] = tone.Ink.G / 255f; f[14] = tone.Ink.B / 255f; f[15] = ink;
        f[16] = ownColours ? 1 : 0; f[17] = zoom;
    }
}

/// <summary>A glass colour, how strongly it covers what's behind, and the colour of whatever is written on it.</summary>
internal readonly record struct Tone(Color Fill, float Strength, Color Ink);

internal sealed record Palette(Tone Core, Tone Item, Tone App, Tone On, Tone Panel)
{
    private static readonly Color Dark = Color.FromArgb(22, 33, 58), Sun = Color.FromArgb(255, 201, 60);

    /// <param name="colour">Null for clear glass.</param>
    /// <param name="solid">Windows' transparency effects are off, so nothing should show through.</param>
    public static Palette For(Color? colour, bool solid)
    {
        float Hide(float strength) => solid ? 1 : strength;
        if (colour is not { } c)
            return new(new(Color.White, Hide(.6f), Dark), new(Color.White, Hide(.6f), Dark), new(Color.White, Hide(.66f), Dark), new(Sun, Hide(.84f), Dark), new(Color.White, Hide(.8f), Dark));

        var ink = Contrast(c, Color.White) >= 3 ? Color.White : Dark;
        // "On" has to stand out from every colour someone might pick.
        var on = Contrast(c, Color.White) >= 1.9 ? new Tone(Color.White, Hide(.93f), Dark) : new Tone(Dark, Hide(.9f), Color.White);
        return new(new(c, Hide(.74f), ink), new(c, Hide(.7f), ink), new(Mix(c, Color.White, .62f), Hide(.78f), Dark), on, new(Mix(c, Color.White, .86f), Hide(.88f), Dark));
    }

    private static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>The WCAG contrast ratio, from 1 (same) to 21 (black on white).</summary>
    public static double Contrast(Color a, Color b)
    {
        double la = Light(a), lb = Light(b);
        return (Math.Max(la, lb) + .05) / (Math.Min(la, lb) + .05);

        static double Light(Color c) => .2126 * Line(c.R) + .7152 * Line(c.G) + .0722 * Line(c.B);
        static double Line(byte v) { var s = v / 255.0; return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }
    }
}
