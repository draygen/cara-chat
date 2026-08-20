using System;
using System.Globalization;
using System.IO;

namespace CaraChat.Shell;

/// <summary>
/// Small, human-readable per-user preferences for the shell itself.
///
/// Deliberately the same shape as the existing voice preference: one file per
/// setting under %LOCALAPPDATA%\CaraChat. A corrupt or missing file falls back
/// to the default rather than throwing — a window that will not open because a
/// saved pane width could not be parsed is a worse bug than a wrong width.
/// </summary>
public static class ShellSettings
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CaraChat");

    public const double MinDockWidth = 320;
    public const double MaxDockWidth = 720;
    public const double DefaultDockWidth = 400;

    public static double LoadDockWidth()
    {
        var raw = Read("cara.dock.width");
        if (raw is null
            || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            return DefaultDockWidth;
        return Clamp(width);
    }

    public static void SaveDockWidth(double width)
        => Write("cara.dock.width", Clamp(width).ToString("0.##", CultureInfo.InvariantCulture));

    public static double Clamp(double width)
        => Math.Min(MaxDockWidth, Math.Max(MinDockWidth, width));

    /// <summary>How large Cara's text is, as a multiplier. Persisted per user.</summary>
    public static double LoadTextScale()
    {
        var raw = Read("text.scale");
        if (raw is null
            || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale))
            return 1.0;
        return scale;
    }

    public static void SaveTextScale(double scale)
        => Write("text.scale", scale.ToString("0.##", CultureInfo.InvariantCulture));

    /// <summary>
    /// Whether Cara speaks. Defaults to on, including when the file is missing or
    /// unreadable — a preference that cannot be read is not a reason to go silent.
    /// </summary>
    public static bool LoadVoiceEnabled()
        => !bool.TryParse(Read("voice.enabled"), out var enabled) || enabled;

    public static void SaveVoiceEnabled(bool enabled)
        => Write("voice.enabled", enabled.ToString());

    private static string? Read(string name)
    {
        try
        {
            var path = Path.Combine(Root, name);
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch { return null; }
    }

    private static void Write(string name, string value)
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(Path.Combine(Root, name), value);
        }
        catch { /* a preference that cannot be saved is not worth a crash */ }
    }
}
