using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens.Components;

// Built anew each time it is drawn. Screens make their header once and reuse it, so colors looked up
// while making it would stay behind when the look changes.
internal sealed class ThemedView(Func<IRenderable> build) : Renderable
{
    protected override Measurement Measure(RenderOptions options, int maxWidth) => build().Measure(options, maxWidth);

    protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => build().Render(options, maxWidth);
}
