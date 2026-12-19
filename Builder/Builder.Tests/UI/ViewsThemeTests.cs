using AwesomeAssertions;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace Builder.Tests.UI;

[Collection(nameof(StaticConsoleTests))]
public sealed class ViewsThemeTests : IDisposable
{
    public static TheoryData<string, Func<IRenderable>> SharedViews => new()
    {
        { "banner", Views.Banner },
        { "heading", () => Views.Heading("Title", "Note") },
        { "section", () => Views.Section("Title") },
        { "highlight", () => Views.Highlight("Text") },
        { "info", () => Views.InfoPanel("Title", "Body") },
        { "warning", () => Views.WarningPanel("Body") },
        { "error", () => Views.ErrorPanel("Title", "Body") },
        { "success", () => Views.SuccessPanel("Title", "Body") },
        { "attention", () => Views.AttentionPanel("Title", ["Point"], severe: true) },
        { "points", () => Views.InfoPointsPanel("Title", ["Point"]) },
        { "checks", () => Views.CheckList([("Label", true, "Detail")]) },
        { "facts", () => Views.Facts([("Label", "Value")]) },
    };

    public void Dispose() => Theme.Use(Themes.Default);

    // A screen makes its header once, so after T it is this same one that is drawn again
    [Theory]
    [MemberData(nameof(SharedViews))]
    public void View_madeBeforeTheLookChanged_isDrawnInTheNewColors(string name, Func<IRenderable> make)
    {
        Theme.Use(Themes.Papyrus);
        var view = make();
        var before = Draw(view);

        // The dark looks share their muted and status colors, a light one changes all of them
        Theme.Use(Themes.SakuraLight);

        Draw(view).Should().NotEqual(before, name).And.Equal(Draw(make()), name);
    }

    private static (string Text, Color Color)[] Draw(IRenderable view)
    {
        using var console = new TestConsole();

        return view.Render(RenderOptions.Create(console, console.Profile.Capabilities), 80)
            .Select(segment => (segment.Text, segment.Style.Foreground)).ToArray();
    }
}
