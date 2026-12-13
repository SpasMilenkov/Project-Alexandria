namespace Builder.UI.Shell.Input;

// A heading that groups choices in a single-select list, with a colored bar down its side so
// each group reads as one block. Choices of one section must be next to each other.
public sealed class ChoiceSection
{
    public required string Title { get; init; }

    // Who the section is for, in plain words
    public string? Subtitle { get; init; }

    // Read on every paint, so a look change recolors the section
    public required Func<string> Color { get; init; }
}
