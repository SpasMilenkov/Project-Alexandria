using AwesomeAssertions;
using Builder.Tests.Support;
using Builder.UI.Shell;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.Tests.UI;

public sealed class SideBySideTests
{
    private const int Wide = 124;

    private static readonly SideBySide Page = new()
    {
        Header = new Text("title\nlead"),
        Aside = new Text("card"),
        Left = new Text("first choice\nsecond choice"),
        Right = new Text("/a/long/path/to/the/log/that/does/not/fit/into/one/column/install.log"),
    };

    [Fact]
    public void Render_wideWindow_startsTheRightSideNextToTheLeft()
    {
        var lines = Plain(Page, Wide);

        lines[0].Should().Be("title".PadRight(64) + "card");
        lines[2].Should().StartWith("first choice".PadRight(64) + "/a/long/path");
        lines.Should().HaveCount(4);
    }

    [Fact]
    public void Render_narrowWindow_putsTheAsideBeforeTheChoices()
    {
        Plain(Page, 78).Should().Equal("title", "lead", "card", "first choice", "second choice", string.Empty,
            "/a/long/path/to/the/log/that/does/not/fit/into/one/column/install.log");
    }

    [Fact]
    public void Render_asideTallerThanTheHeader_isNotCovered()
    {
        var page = new SideBySide { Header = new Text("title"), Aside = new Text("one\ntwo\nthree"), Left = new Text("list"), Right = new Text("detail") };

        Plain(page, Wide).Select(line => line.Length > 64 ? line[64..] : string.Empty).Should().Equal("one", "two", "three", "detail");
    }

    // A drag in one column must not pick up the text next to it
    [Fact]
    public void Areas_textSelectedInAColumn_leavesOutTheOther()
    {
        var areas = Page.Areas(Wide, Shell.MainContentInset);

        Select(areas[1]).Should().Be("title\nlead\nfirst choice\nsecond choice");
        Select(areas[2]).Should().Be("card\n\n/a/long/path/to/the/log/that/does/not/fit/into/one/column/install.log");
    }

    private static string Select(TextArea area)
    {
        var selection = new TextSelection { Anchor = (0, area.FirstColumn), Focus = (100, 0), Area = area };

        return selection.Text(Lines(Inset(Page), Wide + Shell.MainContentInset), Lines(Inset(Page), 10_000));
    }

    private static Padder Inset(IRenderable page) => new(page, new Padding(Shell.MainContentInset, 0, 0, 0));

    private static string[] Plain(IRenderable page, int width) =>
        Lines(page, width).Select(line => string.Concat(line.Select(segment => segment.Text)).TrimEnd()).ToArray();

    private static List<SegmentLine> Lines(IRenderable page, int width) => SegmentLines.Render(page, width);
}
