using System.Text.RegularExpressions;
using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Catalog;
using Builder.Common;
using Builder.Configuration;
using Builder.Network;

namespace Builder.Tests.Integration;

// The backup code reads a stack through `docker compose config`, so the Compose file the Builder
// generates is checked through the same command and a real setup, not by its text.
[Trait("Category", "Docker")]
public sealed class GeneratedComposeBackupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("builder-compose-backup-").FullName;
    private readonly string _project = "builder-generated-" + Guid.NewGuid().ToString("N")[..12];
    private readonly DockerCli _docker = new(new ProcessRunner());
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private bool _started;

    private string ComposeFile => Path.Combine(_folder, "docker-compose.yml");
    private string OverrideFile => Path.Combine(_folder, "docker-compose.fixture.yml");
    private string BackupFolder => Path.Combine(_folder, "backups");

    [DockerFact]
    public void GeneratedCompose_beforeSetup_givesTheBackupContainerItsVolumes()
    {
        var mounts = ReadMounts(repository: null);

        mounts.Should().BeEquivalentTo(new ComposeMounts
        {
            DataVolume = _project + "_postgres_18_local_data",
            ClientVolume = _project + "_pgbackrest_local_client",
            ServerVolume = _project + "_pgbackrest_local_server",
            RepositorySource = _project + "_pgbackrest_local_repository",
            RepositoryIsFolder = false,
        });
    }

    [DockerFact]
    public void GeneratedCompose_afterSetup_mountsTheChosenFolder()
    {
        var mounts = ReadMounts(repository: "/backups/alexandria-pgbackrest");

        mounts.RepositorySource.Should().Be("/backups/alexandria-pgbackrest");
        mounts.RepositoryIsFolder.Should().BeTrue();
    }

    [DockerFact]
    public void GeneratedStack_setUp_takesFullAndIncrementalBackupsIntoTheFolder()
    {
        Generate();
        ProtectedFile.WriteAtomic(OverrideFile, $"""
            services:
              postgres:
                build: !reset null
                image: {PgBackRestTestStack.Image}
                pull_policy: never
              pgbackrest:
                build: !reset null
                image: {PgBackRestTestStack.Image}
                pull_policy: never
            """);
        _started = true;
        Compose("up", "--detach", "--no-build", "--pull", "never", "postgres");
        var database = new AlexandriaDatabase
        {
            ContainerId = Compose("ps", "--quiet", "--no-trunc", "postgres").Trim(),
            ContainerName = "postgres",
            Project = _project,
            Running = true,
        };
        _docker.WaitForDatabase(database.ContainerId, "The database", TimeSpan.FromMinutes(2), _token);
        var pg = new PgBackRestDocker(new ProcessRunner());

        var setup = new BackupSetup(pg, new BackupFolders { Default = BackupFolder }, TimeProvider.System)
            .Run(pg.ReadStack(database, _token), new BackupSetupRequest { Folder = BackupFolder, EncryptLocal = false }, null, _token);

        setup.FirstBackups.Should().ContainSingle().Which.Kind.Should().Be(BackupKind.Full);
        File.ReadAllText(Path.Combine(_folder, ".env")).Should().Contain($"{BackupSetup.RepositoryVariable}='{setup.Folder}'");

        database = database with { ContainerId = Compose("ps", "--quiet", "--no-trunc", "postgres").Trim() };
        var regular = new RegularBackup(pg);

        // What the schedule's daily run decides right after setup's full backup.
        var due = regular.Due(database, DateTimeOffset.UtcNow, _token);

        due.Should().Be(BackupKind.Incremental);
        regular.Run(database, due, null, _token).Backups.Should().ContainSingle().Which.Kind.Should().Be(BackupKind.Incremental);
        regular.Due(database, DateTimeOffset.UtcNow.AddDays(7), _token).Should().Be(BackupKind.Full);
    }

    public void Dispose()
    {
        if (_started)
        {
            _docker.Run(["compose", .. ComposeArguments(), "down", "--volumes", "--timeout", "60"], TimeSpan.FromMinutes(3), CancellationToken.None);

            // Once setup names a folder, no service uses the stand-in volume and `down` keeps it.
            _docker.Run(["volume", "rm", "--force", _project + "_pgbackrest_local_repository"], TimeSpan.FromMinutes(1), CancellationToken.None);

            // The repository belongs to Postgres's user, so only a container can empty it.
            if (Directory.Exists(BackupFolder))
            {
                _docker.Run(["run", "--rm", "--network", "none", "--volume", BackupFolder + ":/backups", "--entrypoint", "find",
                    PgBackRestTestStack.Image, "/backups", "-mindepth", "1", "-delete"], TimeSpan.FromMinutes(1), CancellationToken.None);
            }
        }

        Directory.Delete(_folder, recursive: true);
    }

    private ComposeMounts ReadMounts(string? repository)
    {
        Generate();

        if (repository is not null) File.AppendAllText(Path.Combine(_folder, ".env"), $"{BackupSetup.RepositoryVariable}='{repository}'\n");

        return ComposeMounts.Read(Compose("config", "--format", "json"))!;
    }

    // Placeholders for every value the file demands, so only what backups touch is real.
    private void Generate()
    {
        var compose = new ConfigurationService(new TemplateService("Local")).GenerateDockerCompose(new InstallationConfig
        {
            Features = new FeatureSelection(),
            Ports = new Dictionary<string, int> { ["HTTP_PORT"] = 80, ["HTTPS_PORT"] = 443 },
            ProjectName = _project,
            PublicEndpoint = new PublicEndpoint { Host = "192.0.2.10", HttpsPort = 443 },
            InstallPath = _folder,
            SourceRoot = SourceRoot(),
        });
        File.WriteAllText(ComposeFile, compose);

        // The project name in the env file names the project, as in a real installation.
        var values = Regex.Matches(compose, @"\$\{(?<name>[A-Z0-9_]+):\?").Select(match => match.Groups["name"].Value)
            .Distinct().Select(name => name == "COMPOSE_PROJECT_NAME" ? $"{name}={_project}" : name + "=placeholder");
        File.WriteAllLines(Path.Combine(_folder, ".env"), values);
    }

    private string[] ComposeArguments()
    {
        string[] files = File.Exists(OverrideFile) ? ["--file", ComposeFile, "--file", OverrideFile] : ["--file", ComposeFile];

        return ["--project-directory", _folder, .. files];
    }

    private string Compose(params string[] arguments) =>
        DockerCli.Require(_docker.Run(["compose", .. ComposeArguments(), .. arguments], TimeSpan.FromMinutes(3), _token),
            "docker compose " + arguments[0] + " failed.").StandardOutput;

    private static string SourceRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);

        while (current is not null && !File.Exists(Path.Combine(current.FullName, "scripts", "postgres", "Dockerfile")))
        {
            current = current.Parent;
        }

        return current?.FullName ?? throw new InvalidOperationException("Run these tests from a source checkout.");
    }
}
