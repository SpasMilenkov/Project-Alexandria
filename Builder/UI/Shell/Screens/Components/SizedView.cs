using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// For what is drawn to a given width, which depends on the column it ends up in
internal sealed class SizedView(Func<int, IRenderable> build) : Renderable
{
    protected override Measurement Measure(RenderOptions options, int maxWidth) => build(maxWidth).Measure(options, maxWidth);

    protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => build(maxWidth).Render(options, maxWidth);
}
