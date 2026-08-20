using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace CaraChat;

/// <summary>
/// Lays children out in a row and wraps when the row runs out of width.
///
/// WinUI 3 has no WrapPanel of its own — it lives in the Community Toolkit, and
/// pulling in that package to lay out a dozen tiles would cost more than the
/// forty lines it takes to do it here. Sized tiles only: each child is measured
/// against infinite width, so a child that wants the whole row will get it and
/// wrap on its own.
/// </summary>
public sealed class WrapPanel : Panel
{
    public static readonly DependencyProperty HorizontalSpacingProperty =
        DependencyProperty.Register(nameof(HorizontalSpacing), typeof(double),
            typeof(WrapPanel), new PropertyMetadata(0d, OnLayoutPropertyChanged));

    public static readonly DependencyProperty VerticalSpacingProperty =
        DependencyProperty.Register(nameof(VerticalSpacing), typeof(double),
            typeof(WrapPanel), new PropertyMetadata(0d, OnLayoutPropertyChanged));

    public double HorizontalSpacing
    {
        get => (double)GetValue(HorizontalSpacingProperty);
        set => SetValue(HorizontalSpacingProperty, value);
    }

    public double VerticalSpacing
    {
        get => (double)GetValue(VerticalSpacingProperty);
        set => SetValue(VerticalSpacingProperty, value);
    }

    private static void OnLayoutPropertyChanged(
        DependencyObject sender, DependencyPropertyChangedEventArgs args)
        => (sender as WrapPanel)?.InvalidateMeasure();

    protected override Size MeasureOverride(Size available)
    {
        // An unconstrained width (inside a horizontal StackPanel, say) would
        // wrap nowhere; treat it as one row and let the parent clip.
        var limit = double.IsInfinity(available.Width) ? double.MaxValue : available.Width;
        double rowWidth = 0, rowHeight = 0, totalWidth = 0, totalHeight = 0;

        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = child.DesiredSize;
            var advance = rowWidth == 0 ? size.Width : rowWidth + HorizontalSpacing + size.Width;

            if (advance > limit && rowWidth > 0)
            {
                totalWidth = Math.Max(totalWidth, rowWidth);
                totalHeight += rowHeight + VerticalSpacing;
                rowWidth = size.Width;
                rowHeight = size.Height;
                continue;
            }

            rowWidth = advance;
            rowHeight = Math.Max(rowHeight, size.Height);
        }

        totalWidth = Math.Max(totalWidth, rowWidth);
        totalHeight += rowHeight;
        return new Size(
            double.IsInfinity(available.Width) ? totalWidth : Math.Min(totalWidth, available.Width),
            totalHeight);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0, y = 0, rowHeight = 0;

        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > final.Width)
            {
                x = 0;
                y += rowHeight + VerticalSpacing;
                rowHeight = 0;
            }

            child.Arrange(new Rect(x, y, size.Width, size.Height));
            x += size.Width + HorizontalSpacing;
            rowHeight = Math.Max(rowHeight, size.Height);
        }

        return final;
    }
}
