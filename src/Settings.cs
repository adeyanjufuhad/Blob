using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlobApp;

public sealed class Settings
{
    public const int MaxFavourites = 6;

    public List<string>? Favourites { get; set; }
    /// <summary>"#RRGGBB", or null for clear glass.</summary>
    public string? Colour { get; set; }
    public bool Welcomed { get; set; }

    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blob", "settings.json");

    [JsonIgnore]
    public Color? Tint =>
        Colour is ['#', .. { Length: 6 } hex] && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb) ? Color.FromArgb(255, Color.FromArgb(rgb)) : null;

    public static string? Hex(Color? c) => c is { } v ? $"#{v.R:X2}{v.G:X2}{v.B:X2}" : null;

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJson.Default.Settings) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, SettingsJson.Default.Settings));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine($"Blob: couldn't save settings: {e.Message}"); }
    }
}

/// <summary>Generated while building, which starts faster than working it out each time.</summary>
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
