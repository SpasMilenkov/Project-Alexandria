namespace Builder.Backups.Services;

internal static class RowComparison
{
    // Null when every table has the same number of rows on both sides.
    public static string? FindDifference(IReadOnlyDictionary<string, long> database, IReadOnlyDictionary<string, long> copy)
    {
        var differences = database.Keys.Union(copy.Keys).Where(table => Rows(database, table) != Rows(copy, table)).ToArray();

        if (differences.Length == 0) return null;

        var first = differences[0];

        return $"{differences.Length} table(s) differ, starting with {first}: " +
               $"{Describe(Rows(database, first))} in the database, {Describe(Rows(copy, first))} in the copy.";
    }

    private static long? Rows(IReadOnlyDictionary<string, long> tables, string table) =>
        tables.TryGetValue(table, out var rows) ? rows : null;

    private static string Describe(long? rows) => rows is null ? "missing" : $"{rows} rows";
}
