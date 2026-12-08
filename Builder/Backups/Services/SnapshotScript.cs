using System.Text.Json;
using Builder.Backups.Models;

namespace Builder.Backups.Services;

// The psql scripts behind a backup and the lines they report. Standard output belongs to the dump,
// so everything the Builder reads comes over standard error, marked to tell it apart from warnings.
internal static class SnapshotScript
{
    private const string Marker = "@alexandria ";

    private const string ReportToStandardError = @"\o | cat >&2" + "\n";

    private const string Describe =
        """
        SELECT '@alexandria ' || json_build_object('version', current_setting('server_version'));
        SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS has_migrations \gset
        \if :has_migrations
        SELECT '@alexandria ' || json_build_object('migration', max("MigrationId")) FROM public."__EFMigrationsHistory";
        \endif
        SELECT format('SELECT ''@alexandria '' || json_build_object(''table'', %L, ''rows'', count(*)) FROM %I.%I', schemaname || '.' || tablename, schemaname, tablename) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema') ORDER BY schemaname, tablename \gexec

        """;

    public const string Report = ReportToStandardError + Describe;

    // pg_dump joins the snapshot this transaction exports, so rows written meanwhile are in neither
    // the dump nor the counts. psql ignores the exit code of \!, hence the explicit line.
    public const string DumpAndReport = ReportToStandardError +
        """
        BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;
        SELECT pg_export_snapshot() AS snapshot \gset
        \setenv ALEXANDRIA_SNAPSHOT :snapshot
        \! pg_dump --username="${POSTGRES_USER:-postgres}" --dbname="${POSTGRES_DB:-${POSTGRES_USER:-postgres}}" --format=custom --snapshot="$ALEXANDRIA_SNAPSHOT"; echo "@alexandria {\"dumpExit\":$?}" >&2

        """ + Describe + "COMMIT;\n";

    // The script arrives as an argument because psql only accepts backslash commands from a file.
    public static string[] Command(string script) =>
    [
        "sh", "-c",
        "printf '%s' \"$1\" | psql --no-psqlrc --quiet --no-align --tuples-only --set=ON_ERROR_STOP=1 " +
        "--username=\"${POSTGRES_USER:-postgres}\" --dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --file=-",
        "sh", script,
    ];

    public static DatabaseSnapshot Parse(string output)
    {
        var tables = new SortedDictionary<string, long>(StringComparer.Ordinal);
        string? version = null;
        string? migration = null;

        foreach (var line in Lines(output).Where(line => line.StartsWith(Marker, StringComparison.Ordinal)))
        {
            using var document = JsonDocument.Parse(line[Marker.Length..]);
            var report = document.RootElement;

            if (report.TryGetProperty("dumpExit", out var exit) && exit.GetInt32() != 0)
            {
                throw new BackupException("The database could not be dumped." + Detail(output));
            }

            if (report.TryGetProperty("version", out var reported)) version = reported.GetString();
            if (report.TryGetProperty("migration", out var latest)) migration = latest.GetString();

            if (report.TryGetProperty("table", out var table))
            {
                tables[table.GetString()!] = report.GetProperty("rows").GetInt64();
            }
        }

        if (version is null || tables.Count == 0)
        {
            throw new BackupException("The database did not report any tables." + Detail(output));
        }

        return new DatabaseSnapshot { PostgresVersion = version, LatestMigration = migration, Tables = tables };
    }

    // The last lines that are not reports, which is where Postgres says what went wrong. Kept short
    // because a failed restore can quote the rows it stopped at.
    public static string Detail(string output)
    {
        const int maxLength = 300;
        var text = string.Join(" ", Lines(output).Where(line => !line.StartsWith(Marker, StringComparison.Ordinal)).TakeLast(3));

        if (text.Length == 0) return string.Empty;

        return " " + (text.Length <= maxLength ? text : text[..maxLength] + "…");
    }

    private static IEnumerable<string> Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
