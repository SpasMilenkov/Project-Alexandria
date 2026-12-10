namespace Builder.Backups.Services;

// Gives a database's roles back the password hashes they had elsewhere. A database restored or
// created from Compose can hold other passwords than the ones the apps were started with.
internal static class PasswordHashes
{
    private const string Variable = "ALEXANDRIA_PASSWORD_HASHES";

    // The stored hashes of every role that can log in, as a JSON object from role name to hash.
    public const string ReadQuery = "SELECT json_object_agg(rolname, rolpassword) FROM pg_authid WHERE rolcanlogin AND rolpassword IS NOT NULL";

    // Roles the database does not have are skipped, since nothing gave them rights. The hashes reach
    // psql through the environment, because Docker records the arguments of every exec.
    public static void Apply(DockerCli docker, string container, string hashes, TimeSpan timeout, CancellationToken cancellationToken)
    {
        const string script =
            "\\getenv hashes " + Variable + "\n" +
            "SELECT format('ALTER ROLE %I PASSWORD %L', role.rolname, hash.value) " +
            "FROM json_each_text(:'hashes'::json) AS hash JOIN pg_roles AS role ON role.rolname = hash.key \\gexec\n";
        var result = docker.Run(["exec", "--env", Variable, container, .. SnapshotScript.Command(script)], timeout, cancellationToken,
            new Dictionary<string, string> { [Variable] = hashes });

        if (result.TimedOut) throw new BackupException("The passwords could not be given to the database. Docker took too long to answer.");

        // Without the detail, because psql quotes a failed statement and with it a hash.
        if (!result.Succeeded) throw new BackupException("The database did not accept the earlier passwords.");
    }
}
