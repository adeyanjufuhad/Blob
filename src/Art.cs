using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BlobApp;

/// <summary>Icons and words, drawn once into a picture that the glass then shows.</summary>
internal static class Art
{
    /// <summary>Pixels are 32-bit, top row first, colour already multiplied by opacity.</summary>
    public sealed record Sheet(byte[] Pixels, int Width, int Height);

    // Windows ships this icon font. Windows 10 has the older one of the two.
    private static readonly string Glyphs = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private static readonly string Words = Installed("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    public static int Cell(float scale) => (int)Math.Ceiling(60 * scale / 2) * 2;

    /// <summary>Top row: one icon per circle. Bottom row: their names, then the resting label, for the middle.</summary>
    public static Sheet Icons(IReadOnlyList<Item> items, Func<string, Bitmap?> icon, float scale)
    {
        var cell = Cell(scale);
        using var bmp = new Bitmap(cell * (items.Count + 1), cell * 2, PixelFormat.Format32bppPArgb);
        using (var g = Canvas(bmp))
        using (var glyph = new Font(Glyphs, 17 * scale, GraphicsUnit.Pixel))
        using (var letter = new Font(Words, 14 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var label = new Font(Words, 11.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var middle = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        {
            middle.FormatFlags &= ~StringFormatFlags.NoClip;
            for (var i = 0; i <= items.Count; i++)
            {
                var name = i < items.Count ? items[i].Name : "Shortcuts";
                var inset = 2.5f * scale;
                // A word too long for the middle gets smaller letters instead of being cut in two.
                var room = new SizeF(cell - 2 * inset, cell - 2 * inset);
                var fitted = label;
                foreach (var word in name.Split(' '))
                    while (fitted.Size > label.Size * .7f)
                    {
                        g.MeasureString(word, fitted, room, middle, out _, out var lines);
                        if (lines <= 1) break;
                        var smaller = new Font(Words, fitted.Size * .96f, FontStyle.Bold, GraphicsUnit.Pixel);
                        if (fitted != label) fitted.Dispose();
                        fitted = smaller;
                    }
                g.DrawString(name, fitted, Brushes.White, new RectangleF(i * cell + inset, cell + inset, cell - 2 * inset, cell - 2 * inset), middle);
                if (fitted != label) fitted.Dispose();
                if (i == items.Count) break;

                var square = new RectangleF(i * cell, 0, cell, cell);
                if (items[i].Glyph is { } mark) g.DrawString(mark, glyph, Brushes.White, square, middle);
                else if (icon(items[i].Id) is { } picture)
                {
                    var side = MathF.Round(22 * scale / 2) * 2;
                    g.DrawImage(picture, i * cell + (cell - side) / 2, (cell - side) / 2, side, side);
                }
                else // an app without an icon shows its first letter
                {
                    using var ink = new SolidBrush(Color.FromArgb(22, 33, 58));
                    g.DrawString(items[i].Name[..1], letter, ink, square, middle);
                }
            }
        }
        return Pixels(bmp);
    }

    /// <summary>A card's words and buttons. Measures itself, so the glass knows how tall to grow.</summary>
    public static (Sheet Sheet, RectangleF[] Buttons, float Height) Card(string title, string body, string[] buttons, int hover, bool focus, float scale)
    {
        const float pad = 20, width = Scene.CardWidth, inner = width - 2 * pad;
        using var probe = new Bitmap(1, 1);
        using var ruler = Canvas(probe);
        using var head = new Font(Words, 16.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var text = new Font(Words, 14 * scale, GraphicsUnit.Pixel);
        using var press = new Font(Words, 13 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var wrap = new StringFormat(StringFormat.GenericTypographic);
        using var middle = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        float headHeight = ruler.MeasureString(title, head, (int)(inner * scale), wrap).Height / scale;
        float bodyHeight = ruler.MeasureString(body, text, (int)(inner * scale), wrap).Height / scale;
        var top = 18 + headHeight + 6 + bodyHeight + 14;
        var height = MathF.Ceiling((top + 32 + 18) / 2) * 2;

        var spots = new RectangleF[buttons.Length];
        var x = pad;
        for (var i = 0; i < buttons.Length; i++)
        {
            var wide = ruler.MeasureString(buttons[i], press, 9999, wrap).Width / scale + 28;
            spots[i] = new(x, top, wide, 32);
            x += wide + 8;
        }

        using var bmp = new Bitmap((int)Math.Round(width * scale), (int)Math.Round(height * scale), PixelFormat.Format32bppPArgb);
        using (var g = Canvas(bmp))
        {
            g.ScaleTransform(1, 1);
            using var ink = new SolidBrush(Color.FromArgb(22, 33, 58));
            g.DrawString(title, head, ink, new RectangleF(pad * scale, 18 * scale, inner * scale, (headHeight + 4) * scale), wrap);
            g.DrawString(body, text, ink, new RectangleF(pad * scale, (24 + headHeight) * scale, inner * scale, (bodyHeight + 4) * scale), wrap);
            for (var i = 0; i < buttons.Length; i++)
            {
                var r = spots[i];
                using var shape = Pill(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale);
                using var fill = new SolidBrush(i == 0 ? Color.FromArgb(hover == i ? 225 : 255, 22, 33, 58) : Color.FromArgb(hover == i ? 56 : 28, 22, 33, 58));
                g.FillPath(fill, shape);
                using var words = new SolidBrush(i == 0 ? Color.White : ink.Color);
                g.DrawString(buttons[i], press, words, new RectangleF(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale), middle);
                if (!focus || hover != i) continue;
                using var ring = Pill((r.X - 3) * scale, (r.Y - 3) * scale, (r.Width + 6) * scale, (r.Height + 6) * scale);
                using var pen = new Pen(ink.Color, 2 * scale);
                g.DrawPath(pen, ring);
            }
        }
        return (Pixels(bmp), spots, height);
    }

    private static GraphicsPath Pill(float x, float y, float w, float h)
    {
        var path = new GraphicsPath();
        path.AddArc(x, y, h, h, 90, 180);
        path.AddArc(x + w - h, y, h, h, 270, 180);
        path.CloseFigure();
        return path;
    }

    private static Graphics Canvas(Bitmap bmp)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    private static Sheet Pixels(Bitmap bmp)
    {
        var data = bmp.LockBits(new(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var bytes = new byte[bmp.Width * bmp.Height * 4];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length); // 32-bit rows have no padding
            return new(bytes, bmp.Width, bmp.Height);
        }
        finally { bmp.UnlockBits(data); }
    }

    private static bool Installed(string font)
    {
        try { using var f = new FontFamily(font); return true; }
        catch (ArgumentException) { return false; }
    }
}
