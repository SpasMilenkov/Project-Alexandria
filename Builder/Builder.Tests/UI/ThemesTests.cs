using AwesomeAssertions;
using Builder.UI.Theming;
using Spectre.Console;

namespace Builder.Tests.UI;

public class ThemesTests
{
    public static TheoryData<string> AllLooks => new(Themes.All.Select(look => look.Id));

    // Text in these colors has to stay readable on the background the look is made for. Pure
    // black and white stand in for the many shades terminals use.
    [Theory]
    [MemberData(nameof(AllLooks))]
    public void TextColors_readOnTheBackgroundTheLookIsFor(string id)
    {
        var look = Themes.Resolve(id);
        var background = look.Light ? new Color(255, 255, 255) : new Color(0, 0, 0);

        foreach (var (name, color) in new[]
                 {
                     ("accent", look.Accent), ("second accent", look.AccentSecondary), ("muted", look.MutedColor),
                     ("success", look.SuccessColor), ("warning", look.WarningColor), ("error", look.ErrorColor),
                 })
        {
            Contrast(color, background).Should().BeGreaterThanOrEqualTo(4.5, $"{look.Id} {name} text must stay readable");
        }
    }

    [Fact]
    public void After_staysAmongTheLooksForTheSameBackground()
    {
        var look = Themes.MintLight;

        for (var press = 0; press < Themes.All.Count; press++)
        {
            look = Themes.After(look);

            look.Light.Should().BeTrue();
        }

        Themes.After(Themes.Sakura).Should().BeSameAs(Themes.Mint);
    }

    [Fact]
    public void DefaultFor_lightTerminal_startsInTheLightVariant()
    {
        Themes.DefaultFor(true).Should().BeSameAs(Themes.MintLight);
        Themes.DefaultFor(false).Should().BeSameAs(Themes.Mint);
        Themes.DefaultFor(null).Should().BeSameAs(Themes.Mint);
    }

    private static double Contrast(Color a, Color b)
    {
        var first = Luminance(a);
        var second = Luminance(b);

        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;

            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
