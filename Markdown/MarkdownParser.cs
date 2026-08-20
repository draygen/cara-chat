using System;
using System.Collections.Generic;
using System.Text;

namespace CaraChat.Markdown;

/// <summary>
/// The small subset of markdown that Cara's replies actually contain.
///
/// Written rather than taken from a library for two reasons. The first is the
/// boundary: this produces <see cref="MarkdownBlock"/>s and nothing else, so
/// text that came from a job posting cannot become a link, an image or a
/// control — only a run with a weight. The second is streaming. A reply arrives
/// a few characters at a time, so the parser sees `**launchd` far more often
/// than it sees a finished document, and an unterminated delimiter has to render
/// as the literal characters rather than swallow the rest of the reply.
/// </summary>
public static class MarkdownParser
{
    public static IReadOnlyList<MarkdownBlock> Parse(string? markdown)
    {
        var blocks = new List<MarkdownBlock>();
        if (string.IsNullOrEmpty(markdown)) return blocks;

        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();
        var code = new List<string>();
        bool inCode = false;

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new MarkdownBlock(BlockKind.Paragraph,
                ParseInlines(string.Join(" ", paragraph))));
            paragraph.Clear();
        }

        void FlushCode()
        {
            // Code is verbatim: no emphasis is parsed inside it.
            blocks.Add(new MarkdownBlock(BlockKind.Code,
                new[] { new MarkdownSpan(string.Join("\n", code), Code: true) }));
            code.Clear();
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();

            if (IsFence(line))
            {
                if (inCode) { FlushCode(); inCode = false; }
                else { FlushParagraph(); inCode = true; }
                continue;
            }
            if (inCode) { code.Add(raw); continue; }

            if (line.Trim().Length == 0) { FlushParagraph(); continue; }

            if (IsRule(line))
            {
                FlushParagraph();
                blocks.Add(new MarkdownBlock(BlockKind.Rule, Array.Empty<MarkdownSpan>()));
                continue;
            }

            int heading = HeadingLevel(line);
            if (heading > 0)
            {
                FlushParagraph();
                blocks.Add(new MarkdownBlock(BlockKind.Heading,
                    ParseInlines(line.TrimStart().Substring(heading).Trim()), Level: heading));
                continue;
            }

            int indent = IndentOf(raw);
            var body = line.TrimStart();

            if (TryBullet(body, out var bulletText))
            {
                FlushParagraph();
                blocks.Add(new MarkdownBlock(BlockKind.Bullet, ParseInlines(bulletText),
                    Indent: indent / 2));
                continue;
            }

            if (TryNumbered(body, out var marker, out var numberedText))
            {
                FlushParagraph();
                blocks.Add(new MarkdownBlock(BlockKind.Numbered, ParseInlines(numberedText),
                    Indent: indent / 2, Marker: marker));
                continue;
            }

            paragraph.Add(body);
        }

        if (inCode && code.Count > 0) FlushCode();
        FlushParagraph();
        return blocks;
    }

    private static bool IsFence(string line) => line.TrimStart().StartsWith("```", StringComparison.Ordinal);

    private static bool IsRule(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < 3) return false;
        char c = trimmed[0];
        if (c != '-' && c != '*' && c != '_') return false;
        foreach (char ch in trimmed) if (ch != c) return false;
        return true;
    }

    private static int HeadingLevel(string line)
    {
        var trimmed = line.TrimStart();
        int level = 0;
        while (level < trimmed.Length && trimmed[level] == '#') level++;
        if (level == 0 || level > 6) return 0;
        // "#hashtag" is not a heading; "# Heading" is.
        return level < trimmed.Length && trimmed[level] == ' ' ? level : 0;
    }

    private static int IndentOf(string raw)
    {
        int spaces = 0;
        foreach (char c in raw)
        {
            if (c == ' ') spaces++;
            else if (c == '\t') spaces += 4;
            else break;
        }
        return spaces;
    }

    private static bool TryBullet(string body, out string text)
    {
        text = "";
        if (body.Length < 2) return false;
        char c = body[0];
        if ((c != '-' && c != '*' && c != '+' && c != '•') || body[1] != ' ') return false;
        text = body.Substring(2).Trim();
        return true;
    }

    private static bool TryNumbered(string body, out string marker, out string text)
    {
        marker = "";
        text = "";
        int digits = 0;
        while (digits < body.Length && char.IsDigit(body[digits])) digits++;
        if (digits == 0 || digits > 3 || digits + 1 >= body.Length) return false;
        char delimiter = body[digits];
        if ((delimiter != '.' && delimiter != ')') || body[digits + 1] != ' ') return false;
        marker = body.Substring(0, digits + 1);
        text = body.Substring(digits + 2).Trim();
        return true;
    }

    // ── inline emphasis ───────────────────────────────────────────────────────

    /// <summary>Split one line into runs of text carrying bold, italic or code.</summary>
    public static IReadOnlyList<MarkdownSpan> ParseInlines(string? text)
    {
        var spans = new List<MarkdownSpan>();
        if (string.IsNullOrEmpty(text)) return spans;

        var literal = new StringBuilder();
        bool bold = false, italic = false;
        int i = 0;

        void Flush()
        {
            if (literal.Length == 0) return;
            spans.Add(new MarkdownSpan(literal.ToString(), bold, italic));
            literal.Clear();
        }

        while (i < text.Length)
        {
            char c = text[i];

            if (c == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    spans.Add(new MarkdownSpan(text.Substring(i + 1, end - i - 1), Code: true));
                    i = end + 1;
                    continue;
                }
            }
            else if (IsDelimiter(text, i, out var delimiter, out int width))
            {
                bool strong = width == 2;
                bool open = strong ? bold : italic;
                // Closing what is already open needs no lookahead. Opening does:
                // a delimiter with no partner ahead is a literal character, which
                // is what keeps a half-streamed "**launchd" readable instead of
                // turning the rest of the reply bold.
                if (open || HasClosing(text, i + width, delimiter, width))
                {
                    Flush();
                    if (strong) bold = !bold; else italic = !italic;
                    i += width;
                    continue;
                }
            }

            literal.Append(c);
            i++;
        }

        Flush();
        return spans;
    }

    private static bool IsDelimiter(string text, int i, out char delimiter, out int width)
    {
        delimiter = text[i];
        width = 0;
        if (delimiter != '*' && delimiter != '_') return false;
        width = (i + 1 < text.Length && text[i + 1] == delimiter) ? 2 : 1;
        // "snake_case_words" must not become italics.
        if (delimiter == '_' && width == 1 && i > 0 && char.IsLetterOrDigit(text[i - 1]))
            return false;
        return true;
    }

    private static bool HasClosing(string text, int from, char delimiter, int width)
    {
        for (int i = from; i < text.Length; i++)
        {
            if (text[i] != delimiter) continue;
            int run = (i + 1 < text.Length && text[i + 1] == delimiter) ? 2 : 1;
            if (run == width) return true;
            if (width == 1 && run == 2) { i++; continue; }
            if (width == 2 && run == 1) continue;
        }
        return false;
    }
}
