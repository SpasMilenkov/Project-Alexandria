namespace Builder.UI.Shell;

// A part of a page that text is selected in on its own. The ends are one past the last.
internal readonly record struct TextArea
{
    public static readonly TextArea Page = new()
    {
        FirstLine = 0,
        EndLine = int.MaxValue,
        FirstColumn = Shell.MainContentInset,
        EndColumn = int.MaxValue,
    };

    public required int FirstLine { get; init; }
    public required int EndLine { get; init; }
    public required int FirstColumn { get; init; }
    public required int EndColumn { get; init; }
}
