using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BlobApp;

public sealed record AppEntry(string Id, string Name);

/// <summary>Everything in the Start menu, how to launch it, and its icon. Call from the UI (STA) thread.</summary>
public static class Apps
{
    private const string Folder = "shell:AppsFolder\\";
    private static readonly Dictionary<string, string?> Icons = [];
    private static List<AppEntry>? _all;

    public static IReadOnlyList<AppEntry> All => _all ??= Load();

    public static void Refresh() => _all = null;

    private static List<AppEntry> Load()
    {
        var found = new List<AppEntry>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string id = item.Path, name = item.Name;
            var web = id.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            var junk = name.Contains("uninstall", StringComparison.OrdinalIgnoreCase);
            if (!web && !junk && name.Length > 0) found.Add(new(id, name));
        }
        return [.. found.DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>A sensible first ring: one browser, then well-known apps that are actually installed.</summary>
    public static List<string> Suggest()
    {
        string[] browsers = ["Google Chrome", "Firefox", "Brave", "Microsoft Edge"];
        string[] others = ["File Explorer", "Spotify", "WhatsApp", "Visual Studio Code", "Notepad", "Discord", "Word", "Photos", "Calculator", "Settings"];
        var names = browsers.Where(Has).Take(1).Concat(others.Where(Has)).Take(6);
        return [.. names.Select(n => All.First(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).Id)];

        static bool Has(string n) => All.Any(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Only launches things that are in the Start menu, never an arbitrary path.</summary>
    public static bool Launch(string id)
    {
        if (All.All(a => a.Id != id)) return false;
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(Folder + id);
        Process.Start(start)?.Dispose();
        return true;
    }

    /// <summary>The app's icon as a PNG data URL, or null if Windows has none.</summary>
    public static string? Icon(string id)
    {
        if (Icons.TryGetValue(id, out var known)) return known;
        string? url = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(Folder + id, IntPtr.Zero, ref iid, out var factory);
            try
            {
                const int SIIGBF_ICONONLY = 0x4;
                factory.GetImage(new Size(48, 48), SIIGBF_ICONONLY, out var hbitmap);
                try { url = ToDataUrl(hbitmap); } finally { Native.DeleteObject(hbitmap); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch (Exception e) { Trace.WriteLine($"Blob icon {id}: {e.Message}"); }
        return Icons[id] = url;
    }

    /// <summary>Image.FromHbitmap drops transparency, so copy the premultiplied pixels ourselves.</summary>
    private static string ToDataUrl(IntPtr hbitmap)
    {
        GetObject(hbitmap, Marshal.SizeOf<BITMAP>(), out var info);
        using var bmp = new Bitmap(info.Width, info.Height, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, bmp.PixelFormat);
        var header = new BITMAPINFOHEADER { Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = bmp.Width, Height = -bmp.Height, Planes = 1, BitCount = 32 };
        var dc = GetDC(IntPtr.Zero);
        try { GetDIBits(dc, hbitmap, 0, (uint)bmp.Height, data.Scan0, ref header, 0); }
        finally { _ = ReleaseDC(IntPtr.Zero, dc); bmp.UnlockBits(data); }
        using var png = new MemoryStream();
        bmp.Save(png, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { void GetImage(Size size, int flags, out IntPtr hbitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr h, int size, out BITMAP info);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, IntPtr bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
