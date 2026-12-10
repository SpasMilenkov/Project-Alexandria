using AwesomeAssertions;
using Builder.UI.Shell;

namespace Builder.Tests.UI;

public class TerminalClipboardTests
{
    [Fact]
    public void Sequence_text_isBase64InsideOsc52() =>
        TerminalClipboard.Sequence("ab12c-de34f").Should().Be("\u001b]52;c;YWIxMmMtZGUzNGY=\u0007");

    [Fact]
    public void Sequence_empty_clearsTheClipboard() =>
        TerminalClipboard.Sequence(string.Empty).Should().Be("\u001b]52;c;\u0007");
}
