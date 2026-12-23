using System.Drawing.Drawing2D;

namespace BlobApp;

/// <summary>Colour and favourite apps. Changes apply straight away, so there is no Save button.</summary>
internal sealed class SettingsWindow : Form
{
    private static readonly (string Name, Color? Colour)[] Colours =
    [
        ("Clear glass", null), ("Ocean", Color.FromArgb(47, 128, 237)), ("Violet", Color.FromArgb(124, 92, 255)), ("Berry", Color.FromArgb(230, 72, 118)),
        ("Coral", Color.FromArgb(255, 122, 89)), ("Sun", Color.FromArgb(250, 214, 90)), ("Mint", Color.FromArgb(47, 191, 143)), ("Ink", Color.FromArgb(34, 40, 56)),
    ];

    private readonly Settings _settings;
    private readonly Label _note = new() { AutoSize = true, Location = new(24, 192) };
    private readonly TextBox _search = new() { Location = new(24, 218), Width = 372, PlaceholderText = "Search your apps", AccessibleName = "Search your apps" };
    private readonly ListView _list = new() { Location = new(24, 252), Size = new(372, 280), View = View.Details, HeaderStyle = ColumnHeaderStyle.None, CheckBoxes = true, FullRowSelect = true, MultiSelect = false, ShowItemToolTips = true, AccessibleName = "Your apps" };
    private readonly ImageList _icons = new() { ColorDepth = ColorDepth.Depth32Bit };
    private readonly System.Windows.Forms.Timer _loadIcons = new() { Interval = 15 };
    private readonly List<string> _chosen;
    private List<AppEntry> _apps = [];
    private bool _filling;

    public event Action? Changed;
    public event Action? TryIt;

    public SettingsWindow(Settings settings)
    {
        _settings = settings;
        _chosen = [.. settings.Favourites ?? []];
        SuspendLayout();
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 9.75f);
        Text = "Customise Blob";
        ClientSize = new(420, 556);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        using (var icon = typeof(SettingsWindow).Assembly.GetManifestResourceStream("blob.ico")!) Icon = new Icon(icon);

        var head = new Font("Segoe UI Semibold", 12);
        Controls.Add(new Label { Text = "Colour", Font = head, AutoSize = true, Location = new(21, 20) });
        var row = new Panel { Location = new(20, 50), Size = new(380, 46), AccessibleName = "Colour", AccessibleRole = AccessibleRole.Grouping };
        var custom = new Button { Text = "Custom…", Location = new(24, 106), Size = new(110, 32), FlatStyle = FlatStyle.System };
        var preview = new Button { Text = "Show me", Location = new(142, 106), Size = new(110, 32), FlatStyle = FlatStyle.System };
        for (var i = 0; i < Colours.Length; i++)
        {
            var (name, colour) = Colours[i];
            var swatch = new Swatch(name, colour) { Location = new(i * 46, 0), Checked = colour == settings.Tint };
            swatch.CheckedChanged += (_, _) => { if (swatch.Checked) Pick(colour); };
            row.Controls.Add(swatch);
        }
        custom.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { FullOpen = true, Color = _settings.Tint ?? Color.CornflowerBlue };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            foreach (var s in row.Controls.OfType<Swatch>()) s.Checked = s.Colour == dialog.Color;
            Pick(dialog.Color);
        };
        preview.Click += (_, _) => TryIt?.Invoke();
        Controls.AddRange([row, custom, preview, new Label { Text = "Favourite apps", Font = head, AutoSize = true, Location = new(21, 164) }, _note, _search, _list]);

        _list.Columns.Add("", 340);
        _list.SmallImageList = _icons;
        _list.ItemCheck += OnCheck;
        _search.TextChanged += (_, _) => FillList();
        _loadIcons.Tick += (_, _) => LoadOneIcon();
        ResumeLayout(true);
        Say("Finding your apps…");
        _search.Enabled = _list.Enabled = false;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _icons.ImageSize = new(LogicalToDeviceUnits(22), LogicalToDeviceUnits(22));
        _list.Columns[0].Width = _list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
        // Reading the Start menu can take seconds on a slow disk, so the window doesn't wait for it.
        var reader = new Thread(() =>
        {
            List<AppEntry> apps = [];
            try { apps = Apps.List(); } catch (Exception x) { System.Diagnostics.Trace.WriteLine($"Blob: couldn't list apps: {x.Message}"); }
            try { BeginInvoke(() => ShowApps(apps)); } catch (InvalidOperationException) { } // closed meanwhile
        }) { IsBackground = true };
        reader.SetApartmentState(ApartmentState.STA);
        reader.Start();
    }

    private void ShowApps(List<AppEntry> apps)
    {
        _apps = apps;
        if (apps.Count == 0) { Say("Windows didn’t return any apps. Close this window and try again."); return; }
        _chosen.RemoveAll(id => apps.All(a => a.Id != id)); // uninstalled since
        _search.Enabled = _list.Enabled = true;
        FillList();
        Say();
        _loadIcons.Start();
    }

    private void Pick(Color? colour)
    {
        _settings.Colour = Settings.Hex(colour);
        _settings.Save();
        Changed?.Invoke();
    }

    private void FillList()
    {
        var find = _search.Text.Trim();
        _filling = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var app in _apps.Where(a => a.Name.Contains(find, StringComparison.OrdinalIgnoreCase)).OrderByDescending(a => _chosen.Contains(a.Id)))
            _list.Items.Add(new ListViewItem(app.Name) { Name = app.Id, ImageKey = app.Id, Checked = _chosen.Contains(app.Id) });
        _list.EndUpdate();
        _filling = false;
        _loadIcons.Interval = 15;
    }

    private void OnCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_filling) return;
        var id = _list.Items[e.Index].Name;
        if (e.NewValue == CheckState.Checked)
        {
            if (_chosen.Count >= Settings.MaxFavourites) { e.NewValue = e.CurrentValue; Say($"That’s {Settings.MaxFavourites}. Untick one first."); return; }
            if (!_chosen.Contains(id)) _chosen.Add(id);
        }
        else _chosen.Remove(id);
        Say();
        _settings.Favourites = [.. _chosen];
        _settings.Save();
        Changed?.Invoke();
    }

    private void Say(string? problem = null) => _note.Text = problem ?? $"{_chosen.Count} of {Settings.MaxFavourites} chosen";

    /// <summary>One at a time and only what's in view, so the window opens instantly.</summary>
    private void LoadOneIcon()
    {
        var top = _list.TopItem?.Index ?? 0;
        for (var i = top; i < Math.Min(_list.Items.Count, top + 14); i++)
        {
            var id = _list.Items[i].Name;
            if (_icons.Images.ContainsKey(id)) continue;
            using var icon = Apps.Icon(id) ?? new Bitmap(1, 1);
            _icons.Images.Add(id, icon);
            _list.Items[i].ImageKey = id;
            _loadIcons.Interval = 15;
            return;
        }
        _loadIcons.Interval = 250; // all loaded; just look now and then in case of scrolling
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _loadIcons.Dispose(); _icons.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>A drop of colour. A radio button underneath, so arrow keys and screen readers just work.</summary>
    private sealed class Swatch : RadioButton
    {
        public Color? Colour { get; }

        public Swatch(string name, Color? colour)
        {
            (Colour, AccessibleName, Size, Appearance) = (colour, name, new(44, 44), Appearance.Button);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            new ToolTip().SetToolTip(this, name);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float u = DeviceDpi / 96f, side = Math.Min(Width, Height);
            g.Clear(Parent?.BackColor ?? Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var drop = new RectangleF(6 * u, 6 * u, side - 12 * u, side - 12 * u);
            using (var fill = new LinearGradientBrush(drop, Colour ?? Color.White, Colour ?? Color.FromArgb(198, 214, 230), 90f)) g.FillEllipse(fill, drop);
            using (var shine = new Pen(Color.FromArgb(150, 255, 255, 255), 1.6f * u)) g.DrawArc(shine, RectangleF.Inflate(drop, -2.4f * u, -2.4f * u), 185, 80);
            if (Colour is null) { using var rim = new Pen(Color.FromArgb(120, 140, 165), 1 * u); g.DrawEllipse(rim, drop); }
            if (!Checked && !Focused) return;
            using var ring = new Pen(Checked ? Color.FromArgb(22, 33, 58) : Color.FromArgb(140, 150, 170), 2 * u) { DashStyle = Focused && !Checked ? DashStyle.Dot : DashStyle.Solid };
            g.DrawEllipse(ring, RectangleF.Inflate(drop, 3.4f * u, 3.4f * u));
        }
    }
}
