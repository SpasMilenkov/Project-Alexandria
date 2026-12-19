using AwesomeAssertions;
using Builder.Tests.Support;
using Builder.UI.Shell;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens;
using Builder.UI.Shell.Screens.Components;
using Spectre.Console;
using Spectre.Console.Testing;

namespace Builder.Tests.UI;

// Pages in the real frame, with its timer and the mouse
[Collection(nameof(StaticConsoleTests))]
public sealed class ShellLiveTests
{
    private const string MouseOff = "\u001b[?1002l";
    private const string ClearClipboard = "\u001b]52;c;\u0007";

    // Longer than the frame timer takes to notice something
    private static readonly TimeSpan SeveralTicks = TimeSpan.FromMilliseconds(500);

    [Fact]
    public void PageDown_afterCopyingOnAPageThatFits_removesTheHighlight()
    {
        var repainted = string.Empty;

        Run(Drag(new FakeKeys(), 6, 15), harness =>
        {
            harness.Shell.SetMain(new Text("highlighted text"), []);
            harness.Shell.Keys.Poll();
            var before = harness.Output.Length;

            harness.Shell.HandleGlobalKey(new ConsoleKeyInfo('\0', ConsoleKey.PageDown, false, false, false));
            Thread.Sleep(SeveralTicks);
            repainted = harness.Output[before..];
        });

        repainted.Should().Contain("highlighted text").And.NotContain("Copied");
    }

    [Fact]
    public void Run_windowWithFewerRowsThanItNeeds_keepsDrawing()
    {
        var output = Run(new FakeKeys(), harness =>
        {
            harness.Shell.SetMain(new Text("one line"), [new KeyHint("Enter", "continue with this"), new KeyHint("R", "check all of it again")]);
            harness.Console.Profile.Width = 18;
            harness.Console.Profile.Height = 8;
            Thread.Sleep(SeveralTicks);
        });

        output.Should().Contain(MouseOff);
    }

    [Fact]
    public void Run_drawingFails_stillRestoresTheTerminal()
    {
        using var harness = Live(new FakeKeys());
        var drawn = 0;

        var run = () => harness.Shell.RunAll([("Test", shell =>
        {
            shell.SetMain(() => drawn++ == 0 ? new Text("fine") : throw new InvalidOperationException("broken page"), [], animated: true);
            Thread.Sleep(SeveralTicks);

            return ScreenOutcome.Continue;
        })]);

        run.Should().Throw<InvalidOperationException>().WithMessage("broken page");
        harness.Output.Should().Contain(MouseOff);
    }

    // Only the first characters of the passphrase were dragged over
    [Fact]
    public void AgreePassphrase_partCopiedWithTheMouse_clearsTheClipboard()
    {
        string? agreed = "not asked";
        var keys = Drag(new FakeKeys(), 6, 12, row: 6).Press(ConsoleKey.Escape);

        var output = Run(keys, harness => agreed = RegularBackupScreen.AgreePassphrase(harness.Shell));

        agreed.Should().BeNull();
        output.Should().Contain(ClearClipboard);
    }

    [Theory]
    [InlineData(72, "wrapped")]
    [InlineData(Shell.MaxContentMeasure, "wrapped")]
    [InlineData(10_000, "as logged")]
    public void LogText_onlyTheLayoutForCopying_showsTheLoggedLines(int width, string shown)
    {
        using var harness = new ShellHarness(new FakeKeys());

        string.Concat(SegmentLines.Render(new LogText(["wrapped"], ["as logged"]), width)[0].Select(segment => segment.Text)).TrimEnd().Should().Be(shown);
    }

    private static string Run(FakeKeys keys, Action<ShellHarness> screen)
    {
        using var harness = Live(keys);

        harness.Shell.RunAll([("Test", _ =>
        {
            screen(harness);

            return ScreenOutcome.Continue;
        })]);

        return harness.Output;
    }

    private static ShellHarness Live(FakeKeys keys)
    {
        var harness = new ShellHarness(keys);
        harness.Console.EmitAnsiSequences();
        harness.Console.Profile.Width = 90;
        harness.Console.Profile.Height = 30;
        harness.Shell.EnableLive = true;

        return harness;
    }

    // Columns and rows count from one, and the page starts in column 6 of row 3
    private static FakeKeys Drag(FakeKeys keys, int from, int to, int row = 3) => keys
        .Press(ConsoleKey.Escape, '\u001b').Text($"[<0;{from};{row}M")
        .Press(ConsoleKey.Escape, '\u001b').Text($"[<32;{to};{row}M")
        .Press(ConsoleKey.Escape, '\u001b').Text($"[<0;{to};{row}m");
}
