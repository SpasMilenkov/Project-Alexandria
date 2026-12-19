using AwesomeAssertions;
using Builder.UI.Shell;
using Builder.UI.Shell.Screens.Components;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.Tests.UI;

[Collection(nameof(StaticConsoleTests))]
public sealed class TextSelectionTests
{
    private const int Width = 30;
    private const string Path = "/home/someone/alexandria/installer-logs/install-20261219.log";

    [Fact]
    public void Text_wrappedPath_isOneLine()
    {
        All(new Text(Path + "\nnext line")).Should().Be(Path + "\nnext line");
    }

    [Fact]
    public void Text_wrappedSentence_getsItsSpacesBack()
    {
        All(new Text("Nothing is installed until you confirm the summary")).Should().Be("Nothing is installed until you confirm the summary");
    }

    [Fact]
    public void Text_calloutAndBox_leavesTheirLinesOut()
    {
        All(new Rows(new Callout(new Text("docker compose --project-name alexandria up -d"), Style.Plain), new Panel("boxed")))
            .Should().Be("docker compose --project-name alexandria up -d\nboxed");
    }

    // The log viewer wraps by itself to scroll by rows
    [Fact]
    public void Text_logWrappedByItsScreen_isOneLinePerEntry()
    {
        string[] rows = ["2026-12-19 pulling the image", "alexandria-api from here", "done"];
        string[] lines = ["2026-12-19 pulling the image alexandria-api from here", "done"];

        All(new LogText(rows, lines, Width)).Should().Be(string.Join("\n", lines));
    }

    [Fact]
    public void Text_partOfTwoLines_takesOnlyTheSelectedCells()
    {
        Copy(new Text("first line\nsecond line"), (0, 8), (1, 7)).Should().Be("line\nsecond");
    }

    // Each of these characters takes two cells
    [Fact]
    public void Text_wideCharacters_areTakenWhole()
    {
        Copy(new Text("日本語 text"), (0, 4), (0, 10)).Should().Be("本語 te");
    }

    [Fact]
    public void Highlight_paintsOnlyTheSelectedCells()
    {
        var style = new Style(Color.Black, Color.Green);
        var selection = new TextSelection { Anchor = (0, 8), Focus = (0, 11) };

        var line = selection.Highlight(Lines(new Text("first line"), Width), style)[0];

        string.Concat(line.Where(segment => segment.Style == style).Select(segment => segment.Text)).Should().Be("line");
        string.Concat(line.Select(segment => segment.Text)).TrimEnd().Should().Be("  first line");
    }

    private static string All(IRenderable page) => Copy(page, (0, 2), (100, 0));

    private static string Copy(IRenderable page, (int Line, int Column) from, (int Line, int Column) to) =>
        new TextSelection { Anchor = from, Focus = to }.Text(Lines(page, Width), Lines(page, 1000));

    private static List<SegmentLine> Lines(IRenderable page, int width) =>
        SegmentLines.Render(new Padder(page, new Padding(Shell.MainContentInset, 0, 0, 0)), width + Shell.MainContentInset);
}
