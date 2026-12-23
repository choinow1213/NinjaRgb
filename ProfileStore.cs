using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace NinjaRgb;

public sealed class RgbProfile
{
    public int Brightness { get; set; } = 5;
    public Dictionary<string, string> Colors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class ProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NinjaRgb");

    public static string ProfilesDir => Path.Combine(AppDataDir, "profiles");
    public static string LastStatePath => Path.Combine(AppDataDir, "last_state.json");

    public static void SaveToFile(string filePath, int brightness, IReadOnlyDictionary<string, Color> colors)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var profile = new RgbProfile
        {
            Brightness = brightness,
            Colors = colors.ToDictionary(kvp => kvp.Key, kvp => ToHex(kvp.Value), StringComparer.OrdinalIgnoreCase)
        };
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, JsonOptions));
    }

    public static RgbProfile? LoadFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            string json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<RgbProfile>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static bool TryParseHex(string? text, out Color color)
    {
        color = Colors.Black;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string clean = text.Trim().TrimStart('#');
        if (clean.Length != 6)
            return false;

        if (!byte.TryParse(clean[..2], System.Globalization.NumberStyles.HexNumber, null, out byte r) ||
            !byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out byte g) ||
            !byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out byte b))
            return false;

        color = Color.FromRgb(r, g, b);
        return true;
    }
}
