using AwesomeAssertions;
using Builder.UI.Shell;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace Builder.Tests.UI;

public sealed class FramePainterTests : IDisposable
{
    private readonly TestConsole _console = new TestConsole().Width(20).Height(5).EmitAnsiSequences();
    private readonly FramePainter _painter;

    public FramePainterTests()
    {
        _painter = new FramePainter(_console);
    }

    [Fact]
    public void Paint_sameFrameAgain_sendsNothing()
    {
        Paint("one", "two");

        Paint("one", "two").Should().BeEmpty();
    }

    [Fact]
    public void Paint_oneRowChanged_sendsOnlyThatRow()
    {
        Paint("one", "two", "three");

        Paint("one", "2", "three").Should().Be("\u001b[2;1H2\u001b[K");
    }

    [Fact]
    public void Paint_shorterFrame_clearsTheRowsLeftOver()
    {
        Paint("one", "two");

        Paint("one").Should().Be("\u001b[2;1H\u001b[K");
    }

    // Clearing after a full row would take its last cell, the frame's border, with it
    [Fact]
    public void Paint_rowAsWideAsTheWindow_isNotClearedAfterwards()
    {
        Paint(new string('x', 20)).Should().EndWith("x");
    }

    [Fact]
    public void Paint_windowChangedSize_sendsTheWholeFrame()
    {
        Paint("one", "two");
        _console.Profile.Width = 30;

        _painter.WindowChanged.Should().BeTrue();
        Paint("one", "two").Should().StartWith("\u001b[2J").And.Contain("one").And.Contain("two");
        _painter.WindowChanged.Should().BeFalse();
    }

    public void Dispose() => _console.Dispose();

    private string Paint(params string[] rows)
    {
        var before = _console.Output.Length;
        var lines = rows.Select(row => new SegmentLine([new Segment(row)])).ToList();
        _painter.Paint(lines, (_console.Profile.Width, _console.Profile.Height));

        return _console.Output[before..];
    }
}
