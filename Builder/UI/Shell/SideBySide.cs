using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell;

// A page in two columns when the window is wide enough for both, and in one below that: the top, the
// header, what is beside the header, the left side and then the right side.
internal sealed class SideBySide : Renderable
{
    // Both columns at their readable measure
    public const int MaxWidth = 2 * Shell.MaxContentMeasure + Gap;

    private const int Gap = 4;
    private const int MinWidth = 104;

    // Over both columns
    public IRenderable? Top { get; init; }

    // Starts the left column; the right side begins next to what follows it
    public IRenderable? Header { get; init; }

    // Starts the right column, next to the header
    public IRenderable? Aside { get; init; }

    public required IRenderable Left { get; init; }

    public IRenderable? Right { get; init; }

    public static bool Fits(int width) => width >= MinWidth;

    // The parts of a wide page that text is selected in, so a drag in one column leaves out the other
    public IReadOnlyList<TextArea> Areas(int width, int inset)
    {
        if (!Fits(width)) return [TextArea.Page];

        var top = AboveColumns(width).Count;
        var right = inset + ColumnWidth(width) + Gap;

        return
        [
            new TextArea { FirstLine = 0, EndLine = top, FirstColumn = inset, EndColumn = int.MaxValue },
            new TextArea { FirstLine = top, EndLine = int.MaxValue, FirstColumn = inset, EndColumn = right - Gap },
            new TextArea { FirstLine = top, EndLine = int.MaxValue, FirstColumn = right, EndColumn = int.MaxValue },
        ];
    }

    protected override Measurement Measure(RenderOptions options, int maxWidth) => new(Math.Min(maxWidth, 1), maxWidth);

    protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
    {
        var lines = Fits(maxWidth) ? Wide(maxWidth) : Stacked(maxWidth);

        return ((IRenderable)new SegmentLines(lines)).Render(options, maxWidth);
    }

    private List<SegmentLine> Stacked(int width)
    {
        List<SegmentLine> lines = [.. Lines(Top, width), .. Lines(Header, width), .. Lines(Aside, width), .. Lines(Left, width)];
        var right = Lines(Right, width);

        if (right.Count > 0) lines.Add([]);

        return [.. lines, .. right];
    }

    private List<SegmentLine> Wide(int width)
    {
        var column = ColumnWidth(width);
        var header = Aside is null ? [] : Lines(Header, column);
        List<SegmentLine> left = [.. header, .. Lines(Left, column)];
        var right = Lines(Aside, column);

        while (right.Count < header.Count) right.Add([]);

        right.AddRange(Lines(Right, column));

        var lines = AboveColumns(width);

        for (var row = 0; row < Math.Max(left.Count, right.Count); row++)
        {
            var line = new SegmentLine();

            if (row < left.Count) line.AddRange(left[row]);

            if (row < right.Count && right[row].Count > 0)
            {
                line.Add(new Segment(new string(' ', column + Gap - line.CellCount())));
                line.AddRange(right[row]);
            }

            lines.Add(line);
        }

        return lines;
    }

    // With nothing beside it, a header has the same width as on any other page
    private List<SegmentLine> AboveColumns(int width) =>
        Aside is null ? [.. Lines(Top, width), .. Lines(Header, Math.Min(width, Shell.MaxContentMeasure))] : Lines(Top, width);

    private static int ColumnWidth(int width) => (width - Gap) / 2;

    private static List<SegmentLine> Lines(IRenderable? part, int width) => part is null ? [] : SegmentLines.Render(part, width);
}
