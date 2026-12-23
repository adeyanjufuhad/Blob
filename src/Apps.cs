using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BlobApp;

public sealed record AppEntry(string Id, string Name);

/// <summary>Everything in the Start menu, how to launch it, and its icon. Call from the window's (STA) thread.</summary>
public static class Apps
{
    private const string Folder = "shell:AppsFolder\\";

    /// <summary>Reads the whole Start menu. Takes a moment, so only the settings window and the very first start do it.</summary>
    public static List<AppEntry> List()
    {
        var found = new List<AppEntry>();
        Guid item = typeof(IShellItem).GUID, many = typeof(IEnumShellItems).GUID, contents = new("94f60519-2850-4924-aa5a-d15e84868039");
        SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref item, out var folder);
        ((IShellItem)folder).BindToHandler(IntPtr.Zero, ref contents, ref many, out var handler);
        var all = (IEnumShellItems)handler;
        while (all.Next(1, out var next, out var got) == 0 && got == 1)
        {
            string? id = Read(next, IdInFolder), name = Read(next, ShownName);
            Marshal.ReleaseComObject(next);
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;
            var web = id.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            var junk = name.Contains("uninstall", StringComparison.OrdinalIgnoreCase);
            if (!web && !junk) found.Add(new(id, name));
        }
        Marshal.ReleaseComObject(all);
        Marshal.ReleaseComObject(folder);
        return [.. found.DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>One app by id, or null if it has been uninstalled.</summary>
    public static AppEntry? Find(string id)
    {
        try
        {
            var item = Open<IShellItem>(id);
            try { return Read(item, ShownName) is { Length: > 0 } name ? new(id, name) : null; }
            finally { Marshal.ReleaseComObject(item); }
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException) { return null; }
    }

    /// <summary>A sensible first ring: one browser, then well-known apps that are actually installed.</summary>
    public static List<string> Suggest()
    {
        string[] browsers = ["Google Chrome", "Firefox", "Brave", "Microsoft Edge"];
        string[] others = ["File Explorer", "Spotify", "WhatsApp", "Visual Studio Code", "Notepad", "Discord", "Word", "Photos", "Calculator", "Settings"];
        var all = List();
        AppEntry? Named(string n) => all.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        return [.. browsers.Select(Named).OfType<AppEntry>().Take(1).Concat(others.Select(Named).OfType<AppEntry>()).Take(Settings.MaxFavourites).Select(a => a.Id)];
    }

    /// <summary>Only launches things that are in the Start menu, never an arbitrary path.</summary>
    public static bool Launch(string id)
    {
        if (Find(id) is null) return false;
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(Folder + id);
        Process.Start(start)?.Dispose();
        return true;
    }

    /// <summary>The app's icon, or null if Windows has none. The caller disposes it.</summary>
    public static Bitmap? Icon(string id)
    {
        try
        {
            var factory = Open<IShellItemImageFactory>(id);
            try
            {
                const int iconOnly = 0x4;
                factory.GetImage(new Size(48, 48), iconOnly, out var hbitmap);
                try { return Copy(hbitmap); } finally { Native.DeleteObject(hbitmap); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch (Exception e) { Trace.WriteLine($"Blob icon {id}: {e.Message}"); return null; }
    }

    /// <summary>Image.FromHbitmap drops transparency, so copy the premultiplied pixels ourselves.</summary>
    private static Bitmap Copy(IntPtr hbitmap)
    {
        GetObject(hbitmap, Marshal.SizeOf<BITMAP>(), out var info);
        var bmp = new Bitmap(info.Width, info.Height, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, bmp.PixelFormat);
        var header = new BITMAPINFOHEADER { Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = bmp.Width, Height = -bmp.Height, Planes = 1, BitCount = 32 };
        var dc = GetDC(IntPtr.Zero);
        try { GetDIBits(dc, hbitmap, 0, (uint)bmp.Height, data.Scan0, ref header, 0); }
        finally { _ = ReleaseDC(IntPtr.Zero, dc); bmp.UnlockBits(data); }
        return bmp;
    }

    private const uint ShownName = 0, IdInFolder = 0x80018001;

    private static T Open<T>(string id)
    {
        var iid = typeof(T).GUID;
        SHCreateItemFromParsingName(Folder + id, IntPtr.Zero, ref iid, out var item);
        return (T)item;
    }

    private static string? Read(IShellItem item, uint what)
    {
        if (item.GetDisplayName(what, out var text) != 0) return null;
        try { return Marshal.PtrToStringUni(text); } finally { Marshal.FreeCoTaskMem(text); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object made);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems { [PreserveSig] int Next(uint count, out IShellItem item, out uint got); }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { void GetImage(Size size, int flags, out IntPtr hbitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr h, int size, out BITMAP info);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, IntPtr bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
