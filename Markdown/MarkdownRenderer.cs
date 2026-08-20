using System;
using System.Collections.Generic;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace CaraChat.Markdown;

/// <summary>
/// Turns parsed markdown into <see cref="RichTextBlock"/> content.
///
/// Everything it produces is a Paragraph of Runs. There is no path from reply
/// text to a control, a link target or markup — which matters because part of a
/// reply is derived from job postings, and those are external content.
/// </summary>
public static class MarkdownRenderer
{
    /// <summary>Replace a block's content with the rendered markdown.</summary>
    public static void Render(RichTextBlock target, string? markdown, Brush foreground,
                              Brush? codeForeground = null)
    {
        if (target is null) return;
        target.Blocks.Clear();
        target.LineHeight = ChatTypography.LineHeight;
        target.FontSize = ChatTypography.Body;
        target.Foreground = foreground;

        foreach (var block in MarkdownParser.Parse(markdown))
            target.Blocks.Add(ToParagraph(block, foreground, codeForeground ?? foreground));
    }

    private static Paragraph ToParagraph(MarkdownBlock block, Brush foreground, Brush codeForeground)
    {
        var paragraph = new Paragraph { Margin = MarginFor(block) };

        switch (block.Kind)
        {
            case BlockKind.Heading:
                paragraph.FontSize = ChatTypography.Heading(block.Level);
                paragraph.FontWeight = FontWeights.SemiBold;
                break;

            case BlockKind.Bullet:
                // A real bullet glyph and a hanging indent, rather than the "- "
                // the model typed. Nested items step in rather than all sitting
                // flush against the left edge.
                paragraph.TextIndent = -14;
                paragraph.Margin = new Thickness(18 + block.Indent * 16, 2, 0, 2);
                paragraph.Inlines.Add(new Run
                {
                    Text = block.Indent > 0 ? "◦  " : "•  ",
                    Foreground = foreground,
                });
                break;

            case BlockKind.Numbered:
                paragraph.TextIndent = -20;
                paragraph.Margin = new Thickness(24 + block.Indent * 16, 2, 0, 2);
                paragraph.Inlines.Add(new Run
                {
                    Text = $"{block.Marker}  ",
                    Foreground = foreground,
                    FontWeight = FontWeights.SemiBold,
                });
                break;

            case BlockKind.Rule:
                paragraph.Inlines.Add(new Run
                {
                    Text = new string('─', 24),
                    Foreground = codeForeground,
                });
                return paragraph;
        }

        foreach (var span in block.Spans)
            paragraph.Inlines.Add(ToRun(span, foreground, codeForeground,
                                        isCodeBlock: block.Kind == BlockKind.Code));
        return paragraph;
    }

    private static Run ToRun(MarkdownSpan span, Brush foreground, Brush codeForeground,
                             bool isCodeBlock)
    {
        var run = new Run { Text = span.Text, Foreground = foreground };
        if (span.Bold) run.FontWeight = FontWeights.SemiBold;
        if (span.Italic) run.FontStyle = Windows.UI.Text.FontStyle.Italic;
        if (span.Code || isCodeBlock)
        {
            run.FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New");
            run.FontSize = ChatTypography.Code;
            run.Foreground = codeForeground;
        }
        return run;
    }

    private static Thickness MarginFor(MarkdownBlock block) => block.Kind switch
    {
        BlockKind.Heading => new Thickness(0, block.Level <= 2 ? 12 : 8, 0, 4),
        BlockKind.Code => new Thickness(0, 6, 0, 6),
        BlockKind.Rule => new Thickness(0, 8, 0, 8),
        _ => new Thickness(0, 0, 0, 8),
    };
}
