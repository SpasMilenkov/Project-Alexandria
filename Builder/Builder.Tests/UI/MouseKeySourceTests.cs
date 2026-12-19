using AwesomeAssertions;
using Builder.Tests.Support;
using Builder.UI.Shell.Input;

namespace Builder.Tests.UI;

public sealed class MouseKeySourceTests
{
    private readonly FakeKeys _keys = new();
    private readonly List<MouseInput> _mouse = [];
    private ConsoleKeyInfo? _answer;

    [Theory]
    [InlineData("[<0;10;5M", "Press")]
    [InlineData("[<32;10;5M", "Drag")]
    [InlineData("[<0;10;5m", "Release")]
    [InlineData("[<64;10;5M", "WheelUp")]
    [InlineData("[<65;10;5M", "WheelDown")]
    [InlineData("[<2;10;5M", "Other")]
    public void Wait_report_goesToTheHandlerAndNotTheScreen(string report, string kind)
    {
        Report(report).Enter();

        Source().Wait().Key.Should().Be(ConsoleKey.Enter);
        _mouse.Should().Equal(new MouseInput { Kind = Enum.Parse<MouseKind>(kind), Column = 9, Row = 4 });
    }

    [Fact]
    public void Poll_severalReports_takesThemAllAtOnce()
    {
        Report("[<0;1;1M");
        Report("[<32;2;1M");
        Report("[<0;2;1m");

        Source().Poll().Should().BeNull();
        _mouse.Should().HaveCount(3);
    }

    [Fact]
    public void Wait_escapeAndOtherKeys_keepTheirOrder()
    {
        _keys.Press(ConsoleKey.Escape, '\u001b').Press(ConsoleKey.Escape, '\u001b').Text("[x");
        var source = Source();

        Enumerable.Range(0, 4).Select(_ => source.Wait().KeyChar).Should().Equal('\u001b', '\u001b', '[', 'x');
        _mouse.Should().BeEmpty();
    }

    [Fact]
    public void Wait_handlerAnswersWithAKey_passesItOn()
    {
        _answer = new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false);
        Report("[<65;1;1M");

        Source().Wait().Key.Should().Be(ConsoleKey.DownArrow);
    }

    private MouseKeySource Source() => new(_keys, mouse =>
    {
        _mouse.Add(mouse);

        return _answer;
    })
    { Enabled = true };

    private FakeKeys Report(string report) => _keys.Press(ConsoleKey.Escape, '\u001b').Text(report);
}
