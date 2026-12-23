using System.Diagnostics;
using System.Text.Json;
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

public sealed class Settings
{
    public List<string>? Favourites { get; set; }
    public bool Welcomed { get; set; }

    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blob");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }
}

/// <summary>The tray icon and everything the bubble's circles do.</summary>
internal sealed class BlobContext : ApplicationContext
{
    private const int MaxFavourites = 6, StudyMinutes = 25;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly Settings _settings = Settings.Load();
    private readonly BubbleWindow _bubble;
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _study = new() { Interval = 1000 };
    private readonly RegisteredWaitHandle _poked;
    private DateTime _studyEnds;
    private bool _studyQuieted;

    public BlobContext(EventWaitHandle poke)
    {
        _bubble = new BubbleWindow(Path.Combine(Settings.Folder, "WebView2")) { Contents = Contents, OnAction = ActAsync };
        _bubble.Ready += OnReady;
        _study.Tick += (_, _) => { if (DateTime.UtcNow >= _studyEnds) EndStudy("Nice work. Time for a break."); };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Blob\tCtrl+Alt+Space", null, (_, _) => _bubble.OpenAt(Cursor.Position));
        var pause = new ToolStripMenuItem("Ignore shaking") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => _bubble.Paused = pause.Checked;
        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartsWithWindows };
        startup.CheckedChanged += (_, _) => StartsWithWindows = startup.Checked;
        menu.Items.AddRange([pause, startup, new ToolStripSeparator()]);
        menu.Items.Add("Quit Blob", null, (_, _) => ExitThread());

        using var icon = typeof(Program).Assembly.GetManifestResourceStream("blob.ico")!;
        _tray = new NotifyIcon { Icon = new Icon(icon, SystemInformation.SmallIconSize), Text = "Blob: shake your mouse", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => _bubble.OpenAt(Cursor.Position);

        _bubble.Show();
        _poked = ThreadPool.RegisterWaitForSingleObject(poke, (_, _) => _bubble.BeginInvoke(() => _bubble.OpenAt(Cursor.Position)), null, Timeout.Infinite, false);
    }

    private async void OnReady()
    {
        _settings.Favourites ??= Apps.Suggest();
        foreach (var id in _settings.Favourites) Apps.Icon(id);
        await Switches.ReadAsync();
        if (_settings.Welcomed) return;
        _settings.Welcomed = true;
        _settings.Save();
        _tray.ShowBalloonTip(6000, "Blob is ready", "Shake your mouse to open it.", ToolTipIcon.None);
    }

    private object Contents()
    {
        _ = RefreshAsync(); // show what we last knew straight away, correct it a moment later
        var known = Apps.All.ToDictionary(a => a.Id);
        var apps = (_settings.Favourites ?? []).Where(known.ContainsKey).Select(id => new { id, name = known[id].Name, icon = Apps.Icon(id) });
        return new { sw = Switches.Last, apps, study = _study.Enabled };
    }

    private async Task RefreshAsync() => _bubble.Send(new { type = "switches", sw = await Switches.ReadAsync() });

    private async Task<object?> ActAsync(string action, JsonElement m)
    {
        switch (action)
        {
            case "launch":
                Apps.Launch(m.GetProperty("id").GetString() ?? "");
                return null;
            case "toggle":
                var result = await Switches.ToggleAsync(m.GetProperty("key").GetString() ?? "");
                return new { type = "toggled", key = m.GetProperty("key").GetString(), result, sw = await Switches.ReadAsync() };
            case "study":
                if (_study.Enabled) { EndStudy(null); return null; }
                return StartStudy();
            case "apps":
                Apps.Refresh();
                return new { type = "apps", all = Apps.All, chosen = _settings.Favourites, max = MaxFavourites };
            case "icon":
                var id = m.GetProperty("id").GetString() ?? "";
                return Apps.All.Any(a => a.Id == id) ? new { type = "icon", id, url = Apps.Icon(id) } : null;
            case "favourites":
                _settings.Favourites = [.. m.GetProperty("ids").EnumerateArray().Select(e => e.GetString()!).Where(i => Apps.All.Any(a => a.Id == i)).Distinct().Take(MaxFavourites)];
                _settings.Save();
                return null;
            default:
                return null;
        }
    }

    private object StartStudy()
    {
        _studyQuieted = Switches.Last.Moon == false && Switches.SetQuiet(true).Ok; // only undo what we changed
        _studyEnds = DateTime.UtcNow.AddMinutes(StudyMinutes);
        _study.Start();
        _tray.Text = $"Blob: studying until {DateTime.Now.AddMinutes(StudyMinutes):t}";
        return new { type = "studying", minutes = StudyMinutes, quiet = _studyQuieted || Switches.Last.Moon == true };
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
        if (disposing) { _poked.Unregister(null); _tray.Dispose(); _study.Dispose(); _bubble.Dispose(); }
        base.Dispose(disposing);
    }
}
