using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell;

// Text picked with the mouse on a page, from one cell to another like in a text editor. It counts
// the page's lines rather than the window's rows, so it stays with its text while the page scrolls.
internal sealed partial record TextSelection
{
    public required (int Line, int Column) Anchor { get; init; }

    public TextArea Area { get; init; } = TextArea.Page;

    // Null until the mouse moved, so a plain click picks nothing
    public (int Line, int Column)? Focus { get; init; }

    public List<SegmentLine> Highlight(IReadOnlyList<SegmentLine> lines, Style style)
    {
        var result = lines.ToList();

        foreach (var (line, from, to) in Ranges(lines))
        {
            result[line] = Paint(lines[line], from, to, style);
        }

        return result;
    }

    // The selected text without the bars and boxes drawn around it. The unwrapped lines are the same
    // page laid out in a very wide window: two lines that are one there were only wrapped to fit.
    public string Text(IReadOnlyList<SegmentLine> lines, IReadOnlyList<SegmentLine> unwrapped)
    {
        var sources = unwrapped.Select(Plain).ToList();
        var text = new StringBuilder();
        string? before = null;

        foreach (var (line, from, to) in Ranges(lines))
        {
            var whole = Slice(lines[line], Area.FirstColumn, Area.EndColumn);

            if (BoxEdge().IsMatch(whole)) continue;

            whole = WithoutDrawing(whole).Trim();

            var part = WithoutDrawing(Slice(lines[line], from, to)).TrimEnd();

            if (before is not null)
            {
                var separator = Separator(before, whole, sources);
                text.Append(separator);

                if (separator != "\n") part = part.TrimStart();
            }

            text.Append(part);
            before = whole;
        }

        return text.ToString().Trim('\n');
    }

    private static string Separator(string before, string after, List<string> sources)
    {
        if (before.Length == 0 || after.Length == 0) return "\n";
        if (sources.Any(source => source.Contains(before + after, StringComparison.Ordinal))) return string.Empty;

        return sources.Any(source => source.Contains(before + " " + after, StringComparison.Ordinal)) ? " " : "\n";
    }

    // The selected cells of each line, from its first to one past its last, without the blank ends
    private IEnumerable<(int Line, int From, int To)> Ranges(IReadOnlyList<SegmentLine> lines)
    {
        if (Focus is not { } focus) yield break;

        var forward = Anchor.CompareTo(focus) <= 0;
        var (start, end) = forward ? (Anchor, focus) : (focus, Anchor);

        for (var line = Math.Max(0, start.Line); line <= Math.Min(end.Line, lines.Count - 1); line++)
        {
            var from = line == start.Line ? start.Column : Area.FirstColumn;
            var length = Area.FirstColumn + Slice(lines[line], Area.FirstColumn, Area.EndColumn).TrimEnd().GetCellWidth();
            var to = line == end.Line ? Math.Min(length, end.Column + 1) : length;

            yield return (line, from, Math.Max(from, to));
        }
    }

    private static SegmentLine Paint(SegmentLine line, int from, int to, Style style)
    {
        var painted = new SegmentLine();
        var column = 0;

        foreach (var segment in line.Where(segment => !segment.IsControlCode))
        {
            var (before, inside, after) = Cut(segment.Text, from - column, to - column);

            // Whole pieces rather than single cells, since the frame is laid out again on every move
            if (before.Length > 0) painted.Add(new Segment(before, segment.Style));
            if (inside.Length > 0) painted.Add(new Segment(inside, style));
            if (after.Length > 0) painted.Add(new Segment(after, segment.Style));

            column += segment.CellCount();
        }

        return painted;
    }

    private static string Plain(SegmentLine line) =>
        string.Concat(line.Where(segment => !segment.IsControlCode).Select(segment => segment.Text));

    private static string Slice(SegmentLine line, int from, int to) => Cut(Plain(line), from, to).Inside;

    // Goes by whole characters as they are seen, so one that takes two cells is never cut in half
    private static (string Before, string Inside, string After) Cut(string text, int from, int to)
    {
        var start = text.Length;
        var end = text.Length;
        var column = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);

        while (elements.MoveNext())
        {
            if (column >= from) start = Math.Min(start, elements.ElementIndex);
            if (column >= to) end = Math.Min(end, elements.ElementIndex);
            if (end < text.Length) break;

            column += elements.GetTextElement().GetCellWidth();
        }

        start = Math.Min(start, end);

        return (text[..start], text[start..end], text[end..]);
    }

    private static string WithoutDrawing(string text) => Drawing().Replace(text, string.Empty);

    [GeneratedRegex(@"\A\s*[\u2500-\u257F]+\s*\z")]
    private static partial Regex BoxEdge();

    // The bar of a callout, the sides of a box, the line around a heading and the text cursor
    [GeneratedRegex(@"\A\s*[▌│] ?|\s*│\s*\z|\A\s*─+ | ─+\s*\z|▏")]
    private static partial Regex Drawing();
}
