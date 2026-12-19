namespace Builder.Updates.Services;

// The service names that have a role of their own in an update. The same in every version.
internal static class StackServices
{
    public const string WebServer = "nginx";
    public const string Server = "api";
    public const string Database = "postgres";
    public const string MessageHub = "rabbitmq";

    private const string Backups = "pgbackrest";
    private const string FileStorage = "garage";

    public static readonly IReadOnlyList<string> OneShot = ["rabbitmq-config", "garage-init"];

    // Where the two keep what going back has to bring back. File storage is left out: its blocks are
    // as large as the library, and its metadata alone could point at blocks that are gone.
    public static readonly IReadOnlyDictionary<string, string> KeptPaths = new Dictionary<string, string>
    {
        [Database] = "/var/lib/postgresql",
        [MessageHub] = "/var/lib/rabbitmq",
    };

    // Visitors first, then what uses the data, then the data. The database sends its last changes to
    // the backup container while it stops, so that one goes last.
    public static int StopOrder(string service) => service switch
    {
        WebServer => 0,
        Database or MessageHub => 2,
        FileStorage or Backups => 3,
        _ => 1,
    };
}
