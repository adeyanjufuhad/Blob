using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BlobApp;

/// <summary>
/// The small window the bubble lives in. It is cloaked (invisible) until a shake. Then it photographs the
/// patch of screen it is about to cover, paints that as its own background and appears on top of it, which
/// is what lets the glass blur and bend whatever is really on your screen. The picture stays in memory
/// and is dropped as soon as the bubble is drawn.
/// </summary>
public sealed class BubbleWindow : Form
{
    private const int SizeDip = 420, HotkeyOpen = 1, HotkeyEsc = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private enum Stage { Loading, Idle, Opening, Open, Closing }

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    private readonly ShakeDetector _shake = new();
    private readonly string _dataFolder;
    private CoreWebView2SharedBuffer? _shot;
    private Stage _stage = Stage.Loading;
    private bool _byKeyboard;

    /// <summary>Asked for just before opening: what the bubble should contain.</summary>
    public required Func<object> Contents { get; init; }
    /// <summary>Something was pressed in the bubble. Returns a reply to send back, or null.</summary>
    public required Func<string, JsonElement, Task<object?>> OnAction { get; init; }
    public bool Paused { get; set; }
    public event Action? Ready;

    public BubbleWindow(string dataFolder)
    {
        _dataFolder = dataFolder;
        Text = "Blob";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Location = new(-32000, -32000);
        Size = new(SizeDip, SizeDip);
        Controls.Add(_web);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.Cloak(Handle, true);
        Native.DisableTransitions(Handle);
        if (!Native.ListenToMouse(Handle)) Trace.WriteLine("Blob: Windows refused mouse input");
        Native.RegisterHotKey(Handle, HotkeyOpen, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.Space);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        try { await StartWebAsync(); }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("Blob needs Microsoft’s WebView2 Runtime, which is missing on this PC. Install it from Microsoft, then start Blob again.", "Blob");
            Application.Exit();
        }
    }

    private async Task StartWebAsync()
    {
        // A cloaked window counts as "covered", which would pause drawing exactly when we need the first frame.
        var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--disable-features=CalculateNativeWinOcclusion --disable-background-networking" };
        var env = await CoreWebView2Environment.CreateAsync(null, _dataFolder, options);
        await _web.EnsureCoreWebView2Async(env);
        var core = _web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.NewWindowRequested += (_, a) => a.Handled = true;
        var loaded = false;
        core.NavigationStarting += (_, a) => { if (loaded) a.Cancel = true; }; // our one page, nothing else
        core.NavigationCompleted += (_, _) => loaded = true;
        core.WebMessageReceived += OnMessage;
        using var page = new StreamReader(typeof(BubbleWindow).Assembly.GetManifestResourceStream("index.html")!);
        var html = await page.ReadToEndAsync();
        core.ProcessFailed += (_, a) =>
        {
            if (a.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited) return;
            Vanish();
            _stage = Stage.Loading; // "ready" makes it usable again
            loaded = false;
            core.NavigateToString(html);
        };
        core.NavigateToString(html);
    }

    public void Send(object message)
    {
        if (_web.CoreWebView2 is { } core) core.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json));
    }

    public void OpenAt(Point pointer, bool byKeyboard = false)
    {
        if (_stage != Stage.Idle) return;
        _stage = Stage.Opening;
        _byKeyboard = byKeyboard;
        try { Prepare(pointer); }
        catch (Exception e) // Windows won't let anyone photograph the lock screen or an admin prompt
        {
            Trace.WriteLine($"Blob: couldn't open: {e.Message}");
            Vanish();
        }
    }

    private void Prepare(Point pointer)
    {
        var scale = Native.ScaleAt(pointer);
        var area = Screen.FromPoint(pointer).WorkingArea;
        var size = Math.Min((int)Math.Round(SizeDip * scale), Math.Min(area.Width, area.Height));
        var x = Math.Clamp(pointer.X - size / 2, area.Left, area.Right - size);
        var y = Math.Clamp(pointer.Y - size / 2, area.Top, area.Bottom - size);
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, size, size, Native.SWP_NOACTIVATE); // still cloaked

        // Draw the screen straight into memory shared with the page: no file, no encoding.
        _shot = _web.CoreWebView2.Environment.CreateSharedBuffer((ulong)(size * size * 4));
        using (var bmp = new Bitmap(size, size, size * 4, PixelFormat.Format32bppRgb, _shot.Buffer))
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(x, y, 0, 0, bmp.Size);

        var about = JsonSerializer.Serialize(new { type = "open", size, x = (pointer.X - x) / scale, y = (pointer.Y - y) / scale, keys = _byKeyboard, contents = Contents() }, Json);
        _web.CoreWebView2.PostSharedBufferToScript(_shot, CoreWebView2SharedBufferAccess.ReadOnly, about);
    }

    public void CloseBubble()
    {
        if (_stage != Stage.Open) return;
        _stage = Stage.Closing;
        Send(new { type = "close" });
    }

    private void Reveal()
    {
        DropShot();
        if (_stage != Stage.Opening) return;
        _stage = Stage.Open;
        Native.Cloak(Handle, false);
        Native.RegisterHotKey(Handle, HotkeyEsc, 0, (uint)Keys.Escape); // only while open
        if (_byKeyboard) TakeFocus();
        Send(new { type = "go" });
    }

    private void Vanish()
    {
        Native.UnregisterHotKey(Handle, HotkeyEsc);
        Native.Cloak(Handle, true);
        Native.SetWindowPos(Handle, IntPtr.Zero, -32000, -32000, Width, Height, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
        DropShot();
        _shake.Reset();
        _stage = Stage.Idle;
    }

    private void DropShot() { _shot?.Dispose(); _shot = null; }

    private void TakeFocus()
    {
        Native.SetForegroundWindow(Handle);
        _web.Focus();
    }

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var m = doc.RootElement.Clone();
        switch (m.GetProperty("type").GetString())
        {
            case "ready": _stage = Stage.Idle; Ready?.Invoke(); break;
            case "painted": Reveal(); break;
            case "closed": Vanish(); break;
            case "focus": TakeFocus(); break;
            case { } action:
                try { if (await OnAction(action, m) is { } reply) Send(reply); }
                catch (Exception x) { Trace.WriteLine($"Blob: {action} failed: {x.Message}"); }
                break;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_INPUT && Native.TryReadMouse(m.LParam, out var mouse)) OnMouse(mouse);
        else if (m.Msg == Native.WM_HOTKEY)
        {
            if (m.WParam == HotkeyEsc || _stage == Stage.Open) CloseBubble();
            else OpenAt(Cursor.Position, byKeyboard: true);
        }
        base.WndProc(ref m);
    }

    private void OnMouse(in Native.RAWMOUSE mouse)
    {
        const ushort anyPress = 0x1 | 0x4 | 0x10;
        var at = Cursor.Position;
        if (_stage == Stage.Open && (mouse.ButtonFlags & anyPress) != 0 && !Bounds.Contains(at)) { CloseBubble(); return; }
        if (_stage != Stage.Idle || Paused) return;
        if (mouse.ButtonFlags != 0 || Native.AnyButtonDown()) { _shake.Reset(); return; } // dragging or selecting
        if (_shake.Track(at.X, at.Y, Environment.TickCount64, Native.ScaleAt(at)) is { } middle && !Native.ShouldStayQuiet())
            OpenAt(middle);
    }
}
