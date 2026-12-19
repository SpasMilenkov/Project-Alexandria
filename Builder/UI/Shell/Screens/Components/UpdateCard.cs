using Builder.Configuration;
using Builder.UI.Theming;
using Builder.Updates.Models;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// Says that a newer version is out. The only box with a filled heading, so it is noticed next to
// everything else on the welcome screen.
internal static class UpdateCard
{
    private const string Heading = "UPDATE AVAILABLE";

    public static IRenderable Build(AvailableRelease release) => new SizedView(width =>
    {
        // The two borders
        var inner = Math.Max(Heading.Length, width - 2);
        var before = (inner - Heading.Length) / 2;
        var strip = new string(' ', before) + Heading + new string(' ', inner - Heading.Length - before);

        // In one column the card stands above the menu, which should stay on the screen
        var roomy = Shell.HasTwoColumns;
        var body = new List<IRenderable>();

        if (roomy) body.Add(Views.Blank());

        body.Add(new Markup($"[bold {Theme.Active.Ac}]Alexandria {Markup.Escape(release.Label)}[/]"));
        body.Add(Views.Note($"This Builder is {BuilderVersion.Current}."));

        if (roomy) body.Add(Views.Blank());

        body.Add(new Markup("Choose [bold]Update Alexandria[/] to bring an installation up to date."));

        if (release.Notes is { } notes) body.Add(Views.Note($"What is new: {notes}"));
        if (roomy) body.Add(Views.Blank());

        return new Panel(new Rows(
            new Text(strip, Theme.Active.FilledStyle.Decoration(Decoration.Bold)),
            new Padder(new Rows(body), new Padding(2, 0))))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = Theme.Active.AccentStyle,
            Padding = new Padding(0, 0),
            Width = width,
        };
    });
}
