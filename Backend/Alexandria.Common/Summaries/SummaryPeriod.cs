namespace Alexandria.Common.Summaries;

public readonly record struct SummaryPeriod
{
    // A finalized summary is never generated again, so a finished period stays open a little
    // longer. Twelve days puts a year's Wrapped on January 13.
    private static readonly TimeSpan FinalizeDelay = TimeSpan.FromDays(12);

    public SummaryPeriod(DateTime start, DateTime end)
    {
        if (start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Summary periods must be expressed in UTC.");
        }

        if (end <= start)
        {
            throw new ArgumentException("Summary period end must be after its start.");
        }

        Start = start;
        End = end;
    }

    public DateTime Start { get; }

    public DateTime End { get; }

    public DateTime FinalizableFrom => End + FinalizeDelay;

    public static SummaryPeriod ForYear(int year) => new(
        new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    public bool CanFinalizeAt(DateTime utcNow) => FinalizableFrom <= utcNow;
}
