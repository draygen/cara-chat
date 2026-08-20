using System;

namespace CaraChat.Markdown;

/// <summary>
/// How big Cara's text is, in one place.
///
/// The sizes used to be scattered as literals through the XAML, which is fine
/// until the window is a 4K panel and every one of them is four points too
/// small. Scaling is a multiplier on a base size rather than a transform on the
/// visual tree: a ScaleTransform blurs text and breaks hit-testing, and the
/// point is to be able to read it.
/// </summary>
public static class ChatTypography
{
    public const double MinScale = 0.85;
    public const double MaxScale = 2.0;
    public const double DefaultScale = 1.0;
    public const double Step = 0.1;

    private static double _scale = DefaultScale;

    /// <summary>Raised when the scale changes, so open messages can re-render.</summary>
    public static event EventHandler? ScaleChanged;

    public static double Scale
    {
        get => _scale;
        set
        {
            var clamped = Clamp(value);
            if (Math.Abs(clamped - _scale) < 0.001) return;
            _scale = clamped;
            ScaleChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    public static double Clamp(double scale) => Math.Min(MaxScale, Math.Max(MinScale, scale));

    /// <summary>The percentage a user sees in the UI: 100%, 110%, …</summary>
    public static int Percent => (int)Math.Round(_scale * 100);

    // Base sizes, before scaling. Body is 15 rather than the old 14 because the
    // old default was already too small on a high-resolution display at 100%.
    public const double BaseBody = 15;
    public const double BaseCode = 13.5;

    public static double Body => Math.Round(BaseBody * _scale, 1);
    public static double Code => Math.Round(BaseCode * _scale, 1);
    public static double LineHeight => Math.Round(Body * 1.5, 1);

    /// <summary>Heading sizes for levels 1-6, scaled.</summary>
    public static double Heading(int level) => level switch
    {
        1 => Math.Round(BaseBody * 1.55 * _scale, 1),
        2 => Math.Round(BaseBody * 1.32 * _scale, 1),
        3 => Math.Round(BaseBody * 1.15 * _scale, 1),
        _ => Math.Round(BaseBody * 1.05 * _scale, 1),
    };
}
