using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace CaraChat.Markdown;

/// <summary>
/// Binds markdown to a <see cref="RichTextBlock"/>: `md:MarkdownText.Source="{Binding Text}"`.
///
/// Re-rendering on every streamed batch is cheap at reply size, and it keeps the
/// formatting live while the text is still arriving rather than snapping into
/// shape at the end.
/// </summary>
public static class MarkdownText
{
    public static readonly DependencyProperty SourceProperty =
        DependencyProperty.RegisterAttached(
            "Source", typeof(string), typeof(MarkdownText),
            new PropertyMetadata(null, OnChanged));

    public static string GetSource(DependencyObject o) => (string)o.GetValue(SourceProperty);
    public static void SetSource(DependencyObject o, string value) => o.SetValue(SourceProperty, value);

    /// <summary>Colour for inline code and rules. Falls back to the text colour.</summary>
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.RegisterAttached(
            "Accent", typeof(Brush), typeof(MarkdownText),
            new PropertyMetadata(null, OnChanged));

    public static Brush? GetAccent(DependencyObject o) => (Brush?)o.GetValue(AccentProperty);
    public static void SetAccent(DependencyObject o, Brush value) => o.SetValue(AccentProperty, value);

    private static void OnChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not RichTextBlock target) return;
        Attach(target);
        Render(target);
    }

    private static void Attach(RichTextBlock target)
    {
        // The text size is a global setting, so every message already on screen
        // has to re-render when it changes. Unsubscribing on Unloaded keeps a
        // scrolled-away message from being kept alive by the event.
        target.Unloaded -= OnUnloaded;
        target.Loaded -= OnLoaded;
        target.Unloaded += OnUnloaded;
        target.Loaded += OnLoaded;
        ChatTypography.ScaleChanged -= target.OnScaleChanged();
        ChatTypography.ScaleChanged += target.OnScaleChanged();
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is RichTextBlock target) Render(target);
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is RichTextBlock target)
            ChatTypography.ScaleChanged -= target.OnScaleChanged();
    }

    private static void Render(RichTextBlock target)
    {
        var foreground = target.Foreground ?? new SolidColorBrush(Microsoft.UI.Colors.White);
        MarkdownRenderer.Render(target, GetSource(target), foreground, GetAccent(target));
    }

    private static readonly DependencyProperty HandlerProperty =
        DependencyProperty.RegisterAttached(
            "Handler", typeof(System.EventHandler), typeof(MarkdownText),
            new PropertyMetadata(null));

    /// <summary>One stable handler instance per block, so -= actually detaches it.</summary>
    private static System.EventHandler OnScaleChanged(this RichTextBlock target)
    {
        if (target.GetValue(HandlerProperty) is System.EventHandler existing) return existing;
        System.EventHandler handler = (_, _) => Render(target);
        target.SetValue(HandlerProperty, handler);
        return handler;
    }
}
