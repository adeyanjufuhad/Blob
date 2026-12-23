using Microsoft.Win32;

namespace BlobApp;

internal static class Program
{
    /// <summary>Starting Blob while it is already running opens the bubble, so any launcher or macro key can use it.</summary>
    [STAThread]
    private static void Main()
    {
        using var poke = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Blob.Open", out var first);
        if (!first) { poke.Set(); return; }
        ApplicationConfiguration.Initialize();
        using var app = new BlobContext(poke);
        Application.Run(app);
    }
}

/// <summary>The tray icon and everything the bubble's circles do.</summary>
internal sealed class BlobContext : ApplicationContext
{
    private const int StudyMinutes = 25;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly Settings _settings = Settings.Load();
    private readonly BubbleWindow _bubble;
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _study = new() { Interval = 1000 };
    private readonly RegisteredWaitHandle _poked;
    private List<AppEntry> _apps = [];
    private SettingsWindow? _customise;
    private DateTime _studyEnds;
    private bool _studyQuieted;

    public BlobContext(EventWaitHandle poke)
    {
        _bubble = new BubbleWindow { Contents = Contents, IconOf = Apps.Icon, Picked = Pick, Colour = _settings.Tint };
        _bubble.Ready += OnReady;
        _study.Tick += (_, _) => { if (DateTime.UtcNow >= _studyEnds) EndStudy("Nice work. Time for a break."); };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Blob\tCtrl+Alt+Space", null, (_, _) => _bubble.OpenAt(Cursor.Position));
        menu.Items.Add("Customise…", null, (_, _) => Customise());
        var pause = new ToolStripMenuItem("Ignore shaking") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => _bubble.Paused = pause.Checked;
        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartsWithWindows };
        startup.CheckedChanged += (_, _) => StartsWithWindows = startup.Checked;
        menu.Items.AddRange([new ToolStripSeparator(), pause, startup, new ToolStripSeparator()]);
        menu.Items.Add("Quit Blob", null, (_, _) => ExitThread());

        using var icon = typeof(Program).Assembly.GetManifestResourceStream("blob.ico")!;
        _tray = new NotifyIcon { Icon = new Icon(icon, SystemInformation.SmallIconSize), Text = "Blob: shake your mouse", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => _bubble.OpenAt(Cursor.Position);

        _settings.Favourites ??= Apps.Suggest();
        FindApps();
        _bubble.Show();
        _poked = ThreadPool.RegisterWaitForSingleObject(poke, (_, _) => _bubble.BeginInvoke(() => _bubble.OpenAt(Cursor.Position)), null, Timeout.Infinite, false);
    }

    private void FindApps() => _apps = [.. (_settings.Favourites ?? []).Take(Settings.MaxFavourites).Select(Apps.Find).OfType<AppEntry>()];

    private void OnReady()
    {
        _ = RefreshAsync();
        if (_settings.Welcomed) return;
        _settings.Welcomed = true;
        _settings.Save();
        _tray.ShowBalloonTip(6000, "Blob is ready", "Shake your mouse to open it.", ToolTipIcon.None);
    }

    private IReadOnlyList<Item> Contents()
    {
        _ = RefreshAsync(); // show what we last knew straight away, correct it a moment later
        List<Item> items =
        [
            Switch("wifi", "Wi-Fi", "\uE701"), Switch("hotspot", "Hotspot", "\uE88A"), Switch("bt", "Bluetooth", "\uE702"), Switch("moon", "Do not disturb", "\uE708"),
            .. _apps.Select(a => new Item { Kind = ItemKind.App, Id = a.Id, Name = a.Name }),
            new() { Kind = ItemKind.Study, Id = "study", Name = _study.Enabled ? "End study mode" : "Study mode", Glyph = "\uE945", On = _study.Enabled },
            new() { Kind = ItemKind.Settings, Id = "settings", Name = "Customise", Glyph = "\uE710" },
        ];
        Show(items, Switches.Last);
        return items;

        static Item Switch(string id, string name, string glyph) => new() { Kind = ItemKind.Switch, Id = id, Name = name, Glyph = glyph };
    }

    private static void Show(IReadOnlyList<Item> items, SwitchState now)
    {
        foreach (var item in items.Where(i => i.Kind == ItemKind.Switch && !i.Busy))
        {
            item.On = item.Id switch { "wifi" => now.Wifi, "hotspot" => now.Hotspot, "bt" => now.Bt, _ => now.Moon };
            item.Missing = item.On is null;
        }
    }

    private async Task RefreshAsync()
    {
        var now = await Switches.ReadAsync();
        _bubble.Change(items => Show(items, now));
    }

    private async void Pick(Item item)
    {
        switch (item.Kind)
        {
            case ItemKind.App:
                _bubble.CloseBubble();
                Apps.Launch(item.Id);
                break;
            case ItemKind.Settings:
                _bubble.CloseBubble();
                Customise();
                break;
            case ItemKind.Study when _study.Enabled:
                EndStudy(null);
                _bubble.CloseBubble();
                break;
            case ItemKind.Study:
                StartStudy();
                break;
            case ItemKind.Switch:
                _bubble.Change(_ => item.Busy = true);
                var result = await Switches.ToggleAsync(item.Id);
                var now = await Switches.ReadAsync();
                _bubble.Change(items => { item.Busy = false; Show(items, now); });
                if (result.Title is null) break;
                if (result.Password is { } password) _bubble.ShowCard(result.Title, result.Detail!, ("Copy password", () => Clipboard.SetText(password)));
                else _bubble.ShowCard(result.Title, result.Detail ?? "");
                break;
        }
    }

    private void Customise()
    {
        if (_customise is { IsDisposed: false }) { _customise.Activate(); return; }
        _customise = new SettingsWindow(_settings);
        _customise.Changed += () => { _bubble.Colour = _settings.Tint; FindApps(); };
        _customise.TryIt += () => _bubble.OpenAt(new(_customise.Right, _customise.Top + _customise.Height / 3));
        _customise.FormClosed += (_, _) => _customise = null;
        _customise.Show();
        _customise.Activate();
    }

    private void StartStudy()
    {
        _studyQuieted = Switches.Last.Moon == false && Switches.SetQuiet(true).Ok; // only undo what we changed
        _studyEnds = DateTime.UtcNow.AddMinutes(StudyMinutes);
        _study.Start();
        _tray.Text = $"Blob: studying until {DateTime.Now.AddMinutes(StudyMinutes):t}";
        var quiet = _studyQuieted || Switches.Last.Moon == true;
        _bubble.ShowCard("Study mode", $"{StudyMinutes} minutes on the clock.\n{(quiet ? "Notifications are silenced until then." : "Notifications are still on.")}");
    }

    private void EndStudy(string? message)
    {
        _study.Stop();
        _tray.Text = "Blob: shake your mouse";
        if (_studyQuieted) Switches.SetQuiet(false); // first, or our own message would be silenced
        _studyQuieted = false;
        if (message is not null) _tray.ShowBalloonTip(8000, "Study time is up", message, ToolTipIcon.None);
    }

    private static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Blob") is not null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Blob", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Blob", false);
        }
    }

    protected override void ExitThreadCore()
    {
        if (_study.Enabled) EndStudy(null);
        _tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _poked.Unregister(null); _tray.Dispose(); _study.Dispose(); _customise?.Dispose(); _bubble.Dispose(); }
        base.Dispose(disposing);
    }
}
