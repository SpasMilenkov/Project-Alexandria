using AwesomeAssertions;
using Builder.UI.Theming;

namespace Builder.Tests.UI;

public class TerminalBackgroundTests
{
    [Theory]
    [InlineData("\u001b]11;rgb:ffff/ffff/ffff\u001b\\\u001b[?62;22c", true)]
    [InlineData("\u001b]11;rgb:fdfd/f6f6/e3e3\u0007\u001b[?1;2c", true)]
    [InlineData("\u001b]11;rgb:1e/1e/2e\u001b\\", false)]
    [InlineData("\u001b]11;rgba:0000/0000/0000/ffff\u001b\\", false)]
    [InlineData("\u001b[?1;2c", null)]
    [InlineData("", null)]
    public void FromReply_readsTheBackgroundColor(string reply, bool? light)
    {
        TerminalBackground.FromReply(reply).Should().Be(light);
    }

    [Theory]
    [InlineData("0;15", true)]
    [InlineData("0;default;7", true)]
    [InlineData("15;0", false)]
    [InlineData("default", null)]
    [InlineData(null, null)]
    public void FromColorFgBg_readsTheBackgroundNumber(string? value, bool? light)
    {
        TerminalBackground.FromColorFgBg(value).Should().Be(light);
    }
}
