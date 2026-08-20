using System.Collections.Generic;

namespace CaraChat.Markdown;

public enum BlockKind
{
    Paragraph,
    Heading,
    Bullet,
    Numbered,
    Code,
    Rule,
}

/// <summary>A run of text with the emphasis that applies to it.</summary>
public sealed record MarkdownSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false)
{
    public static readonly MarkdownSpan Empty = new("");
}

/// <summary>
/// One paragraph, heading or list item, already split into its emphasised runs.
///
/// The model is deliberately small and closed. It describes text and nothing
/// else — no images, no HTML, no links that could carry a target. A reply is
/// partly derived from job postings, which are external content, so the set of
/// things markdown is allowed to turn into is the security boundary: runs of
/// text with a weight and a slant, and never a control or a navigation.
/// </summary>
public sealed record MarkdownBlock(
    BlockKind Kind,
    IReadOnlyList<MarkdownSpan> Spans,
    int Level = 0,
    int Indent = 0,
    string Marker = "")
{
    /// <summary>The block's text with all emphasis dropped. Used for tests and automation names.</summary>
    public string PlainText
    {
        get
        {
            var text = new System.Text.StringBuilder();
            foreach (var span in Spans) text.Append(span.Text);
            return text.ToString();
        }
    }
}
