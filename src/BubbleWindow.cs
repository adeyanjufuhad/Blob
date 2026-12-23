using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BlobApp;

/// <summary>
/// The small see-through window the bubble lives in, parked off screen until a shake. It then takes a
/// picture of the patch of screen it is about to cover, which is what the glass blurs and bends. That
/// picture stays in memory, is overwritten by the next one, and is never saved or sent.
/// Input runs on the window's thread. Drawing has its own thread, which sleeps while nothing moves.
/// </summary>
internal sealed class BubbleWindow : Form
{
    private const int HotkeyOpen = 1, HotkeyEsc = 2, Parked = -32000;

    private enum Stage { Loading, Idle, Open, Closing }

    private readonly ShakeDetector _shake = new();
    private readonly Scene _scene = new();
    private readonly object _gate = new();              // guards everything the drawing thread shares
    private readonly AutoResetEvent _wake = new(false);
    private ScreenPicture? _picture;
    private bool _pictureNew, _quit;
    private Art.Sheet? _icons, _card;
    private Size _cardSize;
    private int _cell;
    private string _iconsFor = "";
    private Stage _stage = Stage.Loading;
    private float _scale = 1;
    private bool _byKeyboard;
    private long _lastMouse;

    private (string Title, string Body, string[] Buttons, Action?[] Actions) _words;
    private RectangleF[] _buttons = [];
    private float _cardHeight;
    private int _button = -1;

    /// <summary>Asked for each time it opens: the circles, clockwise from the top left.</summary>
    public required Func<IReadOnlyList<Item>> Contents { get; init; }
    public required Func<string, Bitmap?> IconOf { get; init; }
    public required Action<Item> Picked { get; init; }
    public Color? Colour { get; set; }
    public bool Paused { get; set; }
    /// <summary>Fires once, when the first shake would work.</summary>
    public event Action? Ready;

    public BubbleWindow()
    {
        Text = "Blob";
        AccessibleName = "Blob shortcuts";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Location = new(Parked, Parked);
        Size = new(Scene.WindowSize, Scene.WindowSize);
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override bool ShowWithoutActivation => true;
    protected override void OnPaint(PaintEventArgs e) { }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_NOREDIRECTIONBITMAP;
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!Native.ListenToMouse(Handle)) Trace.WriteLine("Blob: Windows refused mouse input");
        Native.RegisterHotKey(Handle, HotkeyOpen, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.Space);
        var window = Handle;
        new Thread(() => DrawLoop(window)) { IsBackground = true, Name = "Glass", Priority = ThreadPriority.AboveNormal }.Start();
    }

    // ---------- drawing thread ----------

    private void DrawLoop(IntPtr window)
    {
        GlassRenderer? glass = null;
        var frame = new float[GlassRenderer.FrameFloats];
        var clock = new Stopwatch();
        while (!_quit)
        {
            try
            {
                if (glass is null)
                {
                    glass = new GlassRenderer(window);
                    Rehearse(glass, frame);
                    lock (_gate) _iconsFor = "";
                    BeginInvoke(BecomeReady);
                }
                _wake.WaitOne();
                clock.Restart();
                var last = -1 / 60.0;
                bool moving, open;
                do
                {
                    lock (_gate)
                    {
                        if (_pictureNew && _picture is not null) { glass.SetBackdrop(_picture.Pixels, _picture.Side, _scale); _pictureNew = false; }
                        if (_icons is not null) { glass.SetArt(_icons.Pixels, _icons.Width, _icons.Height); _icons = null; }
                        if (_card is not null) { glass.SetCard(_card.Pixels, _card.Width, _card.Height); _card = null; }
                        if (_picture is null) break;
                        var now = clock.Elapsed.TotalSeconds;
                        moving = _scene.Step((float)(now - last));
                        last = now;
                        open = _scene.Open;
                        _scene.Fill(frame, _picture.Side, _cell, _cardSize);
                    }
                    glass.Draw(frame);
                    if (open || moving) continue;
                    Array.Clear(frame);
                    glass.Draw(frame); // leave nothing behind for next time
                    glass.Trim();
                    BeginInvoke(Vanish);
                } while (moving && !_quit);
            }
            catch (Exception e) when (!_quit) // the graphics driver restarted, or a remote session took over
            {
                Trace.WriteLine($"Blob: drawing failed, starting over: {e.Message}");
                glass?.Dispose();
                glass = null;
                try { BeginInvoke(() => { Vanish(); _stage = Stage.Loading; }); } catch (InvalidOperationException) { return; }
                Thread.Sleep(1000);
            }
        }
        glass?.Dispose();
    }

    /// <summary>Plays one opening off screen, so the graphics driver has done its homework before the first shake.</summary>
    private static void Rehearse(GlassRenderer glass, float[] frame)
    {
        var scale = (float)Native.ScaleAt(Point.Empty);
        var side = (int)Math.Round(Scene.WindowSize * scale);
        var blank = Marshal.AllocHGlobal(side * side * 4);
        try { glass.SetBackdrop(blank, side, scale); } finally { Marshal.FreeHGlobal(blank); }
        var scene = new Scene();
        scene.Start(new(Scene.WindowSize / 2f, Scene.WindowSize / 2f), [new() { Kind = ItemKind.App, Id = "", Name = " " }], scale, false);
        for (var i = 0; i < 12; i++) { scene.Step(.04f); scene.Fill(frame, side, Art.Cell(scale), Size.Empty); glass.Draw(frame); }
        Array.Clear(frame);
        glass.Draw(frame);
        glass.Trim();
    }

    // ---------- opening and closing ----------

    private void BecomeReady()
    {
        _scale = (float)Native.ScaleAt(Point.Empty);
        PrepareIcons(Contents());
        _stage = Stage.Idle;
        Ready?.Invoke();
        Ready = null;
    }

    public void OpenAt(Point pointer, bool byKeyboard = false)
    {
        if (_stage != Stage.Idle) return;
        _byKeyboard = byKeyboard;
        try
        {
            _scale = (float)Native.ScaleAt(pointer);
            var area = Screen.FromPoint(pointer).WorkingArea;
            var side = Math.Min((int)Math.Round(Scene.WindowSize * _scale), Math.Min(area.Width, area.Height));
            var x = Math.Clamp(pointer.X - side / 2, area.Left, area.Right - side);
            var y = Math.Clamp(pointer.Y - side / 2, area.Top, area.Bottom - side);
            var items = Contents();
            lock (_gate)
            {
                if (_picture?.Side != side) { _picture?.Dispose(); _picture = new ScreenPicture(side); }
                _picture.Take(x, y);
                _pictureNew = true;
                PrepareIcons(items);
                _scene.Palette = Palette.For(Colour, Native.WantsSolidColours());
                _scene.Start(new((pointer.X - x) / _scale, (pointer.Y - y) / _scale), items, _scale, !Native.WantsMotion());
                if (byKeyboard) _scene.Hover = 0;
            }
            _wake.Set();
            _stage = Stage.Open;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, side, side, Native.SWP_NOACTIVATE);
            Native.RegisterHotKey(Handle, HotkeyEsc, 0, (uint)Keys.Escape); // only while open
            if (!byKeyboard) return;
            Native.SetForegroundWindow(Handle);
            Announce(0);
        }
        catch (Exception e) // Windows won't let anyone photograph the lock screen or an admin prompt
        {
            Trace.WriteLine($"Blob: couldn't open: {e.Message}");
            Vanish();
        }
    }

    private void PrepareIcons(IReadOnlyList<Item> items)
    {
        var key = $"{_scale}|{string.Join('|', items.Select(i => i.Id + i.Name))}";
        lock (_gate)
        {
            if (key == _iconsFor) return;
            _icons = Art.Icons(items, IconOf, _scale);
            _cell = Art.Cell(_scale);
            _iconsFor = key;
        }
    }

    /// <summary>Changes something the bubble shows, safely, and redraws it.</summary>
    public void Change(Action<IReadOnlyList<Item>> change)
    {
        lock (_gate) change(_scene.Items);
        if (_stage == Stage.Open) _wake.Set();
    }

    public void ShowCard(string title, string body, params (string Label, Action Do)[] extra)
    {
        if (_stage != Stage.Open) return;
        _words = (title, body, ["Done", .. extra.Select(e => e.Label)], [null, .. extra.Select(e => e.Do)]);
        _button = _byKeyboard ? 0 : -1;
        DrawCard();
        lock (_gate) _scene.ShowCard(_cardHeight);
        _wake.Set();
        AccessibleName = $"{title}. {body}";
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    private void DrawCard()
    {
        var (sheet, buttons, height) = Art.Card(_words.Title, _words.Body, _words.Buttons, _button, _byKeyboard, _scale);
        lock (_gate) { _card = sheet; _cardSize = new(sheet.Width, sheet.Height); }
        (_buttons, _cardHeight) = (buttons, height);
    }

    public void CloseBubble()
    {
        if (_stage != Stage.Open) return;
        _stage = Stage.Closing;
        lock (_gate) _scene.Close();
        _wake.Set();
    }

    private void Vanish()
    {
        Native.UnregisterHotKey(Handle, HotkeyEsc);
        Native.SetWindowPos(Handle, IntPtr.Zero, Parked, Parked, Width, Height, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
        AccessibleName = "Blob shortcuts";
        _shake.Reset();
        _stage = Stage.Idle;
    }

    // ---------- mouse and keyboard ----------

    private PointF Logical(Point p) => new(p.X / _scale, p.Y / _scale);

    private int ButtonAt(PointF p)
    {
        PointF c;
        lock (_gate) c = _scene.Centre;
        return Array.FindIndex(_buttons, r => r.Contains(p.X - c.X + Scene.CardWidth / 2, p.Y - c.Y + _cardHeight / 2));
    }

    private void Aim(int circle) { lock (_gate) { if (_scene.Hover == circle) return; _scene.Hover = circle; } _wake.Set(); }
    private void AimButton(int button) { if (_button == button) return; _button = button; DrawCard(); _wake.Set(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_stage != Stage.Open) return;
        var p = Logical(e.Location);
        if (_scene.Card) { AimButton(ButtonAt(p)); return; }
        if (!_scene.Ready) return;
        int? hit;
        lock (_gate) hit = _scene.HitTest(p);
        if (hit is not null || !_byKeyboard) Aim(hit ?? -1);
    }

    protected override void OnMouseLeave(EventArgs e) { if (_stage == Stage.Open && !_byKeyboard) { if (_scene.Card) AimButton(-1); else Aim(-1); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_stage != Stage.Open || e.Button != MouseButtons.Left) { CloseBubble(); return; }
        var p = Logical(e.Location);
        lock (_gate)
        {
            if (_scene.Card ? _scene.InCard(p) : _scene.HitTest(p) is { } hit && (_scene.Pressed = hit) >= -1) { _wake.Set(); return; }
        }
        CloseBubble();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_stage != Stage.Open || e.Button != MouseButtons.Left) return;
        var p = Logical(e.Location);
        if (_scene.Card) { if (ButtonAt(p) is >= 0 and var b) Press(b); return; }
        int? hit; int pressed;
        lock (_gate) { hit = _scene.HitTest(p); pressed = _scene.Pressed; _scene.Pressed = -1; }
        _wake.Set();
        if (hit == -1 && pressed == -1 && _scene.Ready) CloseBubble();
        else if (hit >= 0 && hit == pressed) Pick(hit.Value);
    }

    private void Pick(int i)
    {
        if (_stage == Stage.Open && !_scene.Card && i < _scene.Items.Count && !_scene.Items[i].Busy) Picked(_scene.Items[i]);
    }

    private void Press(int button)
    {
        var action = _words.Actions[button];
        CloseBubble();
        action?.Invoke();
    }

    protected override bool ProcessCmdKey(ref Message m, Keys key)
    {
        if (_stage != Stage.Open) return base.ProcessCmdKey(ref m, key);
        var count = _scene.Card ? _buttons.Length : _scene.Items.Count;
        var at = _scene.Card ? _button : _scene.Hover;
        switch (key)
        {
            case Keys.Escape: CloseBubble(); return true;
            case Keys.Enter or Keys.Space: if (at >= 0) { if (_scene.Card) Press(at); else Pick(at); } return true;
            case Keys.Right or Keys.Down or Keys.Tab: at = (at + 1) % count; break;
            case Keys.Left or Keys.Up or Keys.Tab | Keys.Shift: at = (Math.Max(at, 0) - 1 + count) % count; break;
            default: return base.ProcessCmdKey(ref m, key);
        }
        if (_scene.Card) AimButton(at); else { Aim(at); Announce(at); }
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        const int dpiChanged = 0x02E0;
        if (m.Msg == dpiChanged) return; // we size ourselves for the screen we open on
        if (m.Msg == Native.WM_INPUT && Native.TryReadMouse(m.LParam, out var mouse)) OnRawMouse(mouse);
        else if (m.Msg == Native.WM_HOTKEY)
        {
            if (m.WParam == HotkeyEsc || _stage == Stage.Open) CloseBubble();
            else OpenAt(Cursor.Position, byKeyboard: true);
        }
        base.WndProc(ref m);
    }

    private void OnRawMouse(in Native.RAWMOUSE mouse)
    {
        const ushort anyPress = 0x1 | 0x4 | 0x10;
        if (mouse.ButtonFlags == 0)
        {
            if (_stage != Stage.Idle || Paused) return;
            var now = Stopwatch.GetTimestamp(); // gaming mice report up to 8000 times a second; 160 is plenty
            if (now - _lastMouse < Stopwatch.Frequency / 160) return;
            _lastMouse = now;
        }
        var at = Cursor.Position;
        if (_stage == Stage.Open && (mouse.ButtonFlags & anyPress) != 0 && !Bounds.Contains(at)) { CloseBubble(); return; }
        if (_stage != Stage.Idle || Paused) return;
        if (mouse.ButtonFlags != 0 || Native.AnyButtonDown()) { _shake.Reset(); return; } // dragging or selecting
        if (_shake.Track(at.X, at.Y, Environment.TickCount64, Native.ScaleAt(at)) is { } middle && !Native.ShouldStayQuiet())
            OpenAt(middle);
    }

    protected override void Dispose(bool disposing)
    {
        _quit = true;
        _wake.Set();
        base.Dispose(disposing);
    }

    // ---------- screen readers ----------

    private void Announce(int circle)
    {
        AccessibilityNotifyClients(AccessibleEvents.Focus, circle);
        AccessibilityNotifyClients(AccessibleEvents.Selection, circle);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new Spoken(this);

    /// <summary>The circles are only pixels, so this tells screen readers what they are.</summary>
    private sealed class Spoken(BubbleWindow owner) : ControlAccessibleObject(owner)
    {
        private bool Ring => owner._stage == Stage.Open && !owner._scene.Card;
        public override AccessibleRole Role => AccessibleRole.MenuPopup;
        public override int GetChildCount() => Ring ? owner._scene.Items.Count : 0;
        public override AccessibleObject? GetChild(int i) => Ring && i >= 0 && i < owner._scene.Items.Count ? new Circle(this, owner, i) : null;
        public override AccessibleObject? GetFocused() => Ring && owner._scene.Hover >= 0 ? GetChild(owner._scene.Hover) : this;
    }

    private sealed class Circle(AccessibleObject parent, BubbleWindow owner, int index) : AccessibleObject
    {
        private Item Item => owner._scene.Items[index];
        public override AccessibleObject Parent => parent;
        public override string Name => Item.Missing ? $"{Item.Name}, not available" : Item.Name;
        public override AccessibleRole Role => Item.On is null ? AccessibleRole.PushButton : AccessibleRole.CheckButton;
        public override AccessibleStates State =>
            AccessibleStates.Focusable | (Item.On == true ? AccessibleStates.Checked : 0) | (owner._scene.Hover == index ? AccessibleStates.Focused : 0);
        public override string DefaultAction => "Press";
        public override void DoDefaultAction() => owner.Pick(index);
        public override Rectangle Bounds
        {
            get
            {
                var c = owner._scene.ItemCentre(index);
                float s = owner._scale, r = Scene.ItemRadius;
                return Rectangle.Round(new RectangleF(owner.Left + (c.X - r) * s, owner.Top + (c.Y - r) * s, 2 * r * s, 2 * r * s));
            }
        }
    }
}
