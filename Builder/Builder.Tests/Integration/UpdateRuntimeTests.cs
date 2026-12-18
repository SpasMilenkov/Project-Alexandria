using System.Diagnostics;
using AwesomeAssertions;
using Builder.AudioModels;
using Builder.Backups.Files;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Catalog;
using Builder.Common;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Docker;
using Builder.Network;
using Builder.SystemCheck;
using Builder.Tests.Configuration;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using NSubstitute;

namespace Builder.Tests.Integration;

// Updates a disposable installation with real containers, images and volumes. Its services are
// scripts, apart from the database, and its server changes the database before it becomes healthy.
[Trait("Category", "Docker")]
public sealed class UpdateRuntimeTests : IDisposable
{
    private const string FirstMigration =
        """
        CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY, "ProductVersion" text);
        CREATE TABLE IF NOT EXISTS files (name text);
        INSERT INTO files SELECT 'file ' || g FROM generate_series(1, 5) g WHERE NOT EXISTS (SELECT FROM files);
        INSERT INTO "__EFMigrationsHistory" VALUES ('20261201000000_First', '10.0') ON CONFLICT DO NOTHING;

        """;

    private readonly string _root = Directory.CreateTempSubdirectory("builder-update-runtime-").FullName;
    private readonly string _project = "builder-update-" + Guid.NewGuid().ToString("N")[..12];
    private readonly ProcessRunner _runner = new();
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly List<UpdateStage> _stages = [];
    private readonly List<string> _output = [];
    private readonly ConfigurationService _configuration = new(new MiniTemplates());
    private readonly InstallationContext _context = new();

    private string Target => Path.Combine(_root, "settings");

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_BUILDER_DOCKER_TESTS") == "1" && File.Exists(Path.Combine(Target, "docker-compose.yml")))
        {
            Docker(["compose", "--project-name", _project, "--file", Path.Combine(Target, "docker-compose.yml"), "--env-file", Path.Combine(Target, ".env"),
                "down", "--volumes", "--remove-orphans", "--timeout", "2"]);
            Remove(["volume", "ls", "--quiet", "--filter", "name=" + _project], ["volume", "rm"]);
            Remove(["image", "ls", "--format", "{{.Repository}}:{{.Tag}}", "--filter", "reference=" + _project + "-*"], ["image", "rm"]);
        }

        Directory.Delete(_root, recursive: true);
    }

    // The migration outlasts the patience a server without one would get
    [DockerFact]
    public void Run_slowMigration_isWaitedForAndEverythingRunsTheNewVersion()
    {
        Install();
        AddSettingsFolderTo(Release("0.2.0", Migration(seconds: 12)));

        var result = Update();

        result.Warnings.Should().ContainSingle().Which.Should().Contain("same disk");
        _output.Should().Contain(line => line.StartsWith("Changing the database's structure for"));
        Versions().Should().AllBe("0.2.0");
        Sql("SELECT count(*) || ' ' || max(size) FROM files").Should().Be("5 1");
        Directory.GetDirectories(Path.Combine(_root, "backups")).Should().ContainSingle();
        Require(["volume", "ls", "--quiet", "--filter", "name=before-0.2.0"]).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Count(volume => volume.StartsWith(_project)).Should().Be(2);
        new UpdateFolder(Target).Read()!.Phase.Should().Be(UpdatePhase.Finished);
    }

    // The first change is already in the database when the second one fails
    [DockerFact]
    public void Run_failingMigration_bringsBackTheOldVersionWithEveryRow()
    {
        Install();
        var containers = Images();
        AddSettingsFolderTo(Release("0.2.0", FirstMigration + "DELETE FROM files WHERE name < 'file 4';\nALTER TABLE missing ADD COLUMN size int;\n"));

        var error = Fail();

        error.Message.Should().Contain("server stopped").And.Contain("before-0.1.0 runs again");
        Versions().Should().AllBe("0.1.0");
        Images().Should().BeEquivalentTo(containers);
        Sql("SELECT count(*) FROM files").Should().Be("5");
        Require(["volume", "ls", "--quiet"]).Should().NotContain(_project + "_postgres_18_local_data-before");
        new UpdateFolder(Target).Read().Should().BeNull();
    }

    [DockerFact]
    public void Run_failingBuild_neverStopsTheOldVersion()
    {
        Install();
        var started = Started();
        var release = Release("0.2.0", FirstMigration);
        File.AppendAllText(Path.Combine(release.Source, "mini", "Dockerfile"), "\nRUN exit 1\n");
        AddSettingsFolderTo(release);

        Fail().Message.Should().Contain("could not be built").And.Contain("was not stopped");

        Started().Should().BeEquivalentTo(started);
        _stages.Should().EndWith(UpdateStage.Building);
    }

    [DockerFact]
    public void Run_changedFeatures_addsAndRemovesTheirServices()
    {
        Install(FeatureCatalog.DocumentPreviews.Id);
        AddSettingsFolderTo(Release("0.2.0", Migration(seconds: 0)), FeatureCatalog.Lyrics.Id, FeatureCatalog.DocumentPreviews.Id);

        Update();

        Services().Should().Contain("lyrics-worker").And.NotContain("document-worker");
    }

    [DockerFact]
    public void Run_changedFeaturesAndAFailure_bringsTheOldChoicesBack()
    {
        Install(FeatureCatalog.DocumentPreviews.Id);
        AddSettingsFolderTo(Release("0.2.0", "SELECT 1 / 0;"), FeatureCatalog.Lyrics.Id, FeatureCatalog.DocumentPreviews.Id);

        Fail().Message.Should().Contain("before-0.1.0 runs again");

        Services().Should().Contain("document-worker").And.NotContain("lyrics-worker");
        Sql("SELECT count(*) FROM files").Should().Be("5");
    }

    private static string Migration(int seconds) => FirstMigration +
        $"""
         BEGIN;
         LOCK TABLE "__EFMigrationsHistory" IN ACCESS EXCLUSIVE MODE;
         SELECT pg_sleep({seconds});
         ALTER TABLE files ADD COLUMN size int DEFAULT 1;
         INSERT INTO "__EFMigrationsHistory" VALUES ('20261215000000_Second', '10.0');
         COMMIT;
         """;

    // A finished installation whose settings folder is also its source, as a checkout is by default.
    private void Install(params string[] features)
    {
        WriteSource(Target, "0.1.0", FirstMigration);
        _context.Config = new InstallationConfig
        {
            Features = new FeatureSelection { Enabled = features.ToHashSet() }, ProjectName = _project, InstallPath = Target, SourceRoot = Target,
            PublicEndpoint = new PublicEndpoint { Host = "192.0.2.10", HttpsPort = 8443 },
        };
        var config = InstallationConfigurationResolver.Resolve(_context, new CredentialService());
        config.InstallerVersion = "0.4.0";

        foreach (var (key, value) in GarageCredentialsFileParser.ToEnvValues(new GarageCredentialSet("a", "b", "c", "d", "e", "f")))
        {
            config.EnvironmentValues[key] = value;
        }

        _configuration.BeginGeneration(config, Target);
        EnvGenerator.WriteFile(Path.Combine(Target, ".env"), config.EnvironmentValues);
        _configuration.WriteAllConfigFiles(config, Target);

        var docker = new DockerService(_runner);
        docker.Configure(config, _token);
        docker.ComposeBuild(Target, _output.Add).Should().BeTrue(string.Join('\n', _output));
        docker.ComposeUpAll(Target, _output.Add).Should().BeTrue(string.Join('\n', _output));
        docker.WaitForServices(Target, docker.GetExpectedServices(Target), TimeSpan.FromMinutes(1), ["rabbitmq-config", "garage-init"], null, _output.Add)
            .Should().BeTrue(string.Join('\n', _output));
        config.Stage = "complete";
        _configuration.SaveConfiguration(config, Target);
        _output.Clear();
    }

    private ReleaseFolder Release(string version, string migration)
    {
        var folder = Path.Combine(_root, "download");
        WriteSource(Path.Combine(folder, "Source"), version, migration);
        var templates = Path.Combine(folder, "Templates", "Local", "docker-compose");
        Directory.CreateDirectory(templates);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Templates", "Local", "docker-compose", "storage.yml.template"),
            Path.Combine(templates, "storage.yml.template"));
        File.WriteAllText(Path.Combine(folder, "Builder"), "binary");

        return new ReleaseFolder { Folder = folder, Label = version, Number = Version.Parse(version), Commit = "abc" };
    }

    private ReleaseFolder? _release;

    // What the update screen does: loads the saved settings, changes the named features, resolves them.
    private void AddSettingsFolderTo(ReleaseFolder release, params string[] toggled)
    {
        _release = release;
        _context.Config = new InstallationConfig { Features = new FeatureSelection(), InstallPath = Target, SourceRoot = release.Source };
        InstallationLoader.Load(_context);

        foreach (var feature in toggled)
        {
            _context.Features.SetEnabled(feature, !_context.Features.IsEnabled(feature));
        }
    }

    private UpdateResult Update()
    {
        var checker = Substitute.For<ISystemChecker>();
        checker.IsPortAvailable(Arg.Any<int>()).Returns(true);
        var systemd = Substitute.For<IProcessRunner>();
        systemd.Run(Arg.Any<ProcessStartInfo>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>(), Arg.Any<Action<string>?>(), Arg.Any<Action<string>?>(), Arg.Any<bool>())
            .Returns(new ProcessResult(3, "inactive\n", string.Empty));
        var folders = new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work") };
        var pgBackRest = new PgBackRestDocker(_runner);
        var schedule = new BackupSchedule(systemd, Path.Combine(_root, "units"), ["/old/Builder"]);
        var backupDocker = new BackupDocker(_runner);
        var updateDocker = new UpdateDocker(_runner);
        var docker = new DockerService(_runner);
        var backups = new UpdateBackups(pgBackRest, new RegularBackup(pgBackRest), new DatabaseBackup(backupDocker, folders, TimeProvider.System), folders,
            schedule, new BackupStatusReporter(pgBackRest, schedule, TimeProvider.System), updateDocker);
        var update = new AlexandriaUpdate(_configuration, docker, updateDocker, backups, checker, Substitute.For<IInstallationModelPreparation>(),
            Substitute.For<IHttpsEndpointVerifier>(), new ServerStart(updateDocker, TimeProvider.System) { Patience = TimeSpan.FromSeconds(8) }, TimeProvider.System);
        var database = backupDocker.FindDatabases(_token).Single(found => found.Project == _project);
        var plan = new UpdateCheck(docker, updateDocker, pgBackRest).Run(Target, _release!, database, _token);
        InstallationLoader.Resolve(_context, new CredentialService(), docker);

        return update.Run(_context, plan, new UpdateProgress { OnStage = _stages.Add, OnOutput = _output.Add });
    }

    private UpdateException Fail() => ((Action)(() => Update())).Should().Throw<UpdateException>().Which;

    private static void WriteSource(string folder, string version, string migration)
    {
        Directory.CreateDirectory(Path.Combine(folder, "mini"));
        Directory.CreateDirectory(Path.Combine(folder, "rabbitmq"));

        foreach (var (path, content) in MiniTemplates.SourceFiles)
        {
            File.WriteAllText(Path.Combine(folder, path), content);
        }

        File.WriteAllText(Path.Combine(folder, "mini", "version"), version);
        File.WriteAllText(Path.Combine(folder, "mini", "migrate.sql"), migration);

        foreach (var file in new[] { "definitions.template.json", "rabbitmq.template.conf" })
        {
            File.Copy(Path.Combine(ConfigurationArtifactFixture.FindRepositoryRoot(), "rabbitmq", file), Path.Combine(folder, "rabbitmq", file));
        }
    }

    private string[] Containers() => Require(["ps", "--quiet", "--no-trunc", "--filter", "label=com.docker.compose.project=" + _project])
        .Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private string[] Services() => Inspect("{{index .Config.Labels \"com.docker.compose.service\"}}");

    private string[] Images() => Inspect("{{index .Config.Labels \"com.docker.compose.service\"}} {{.Image}}");

    private string[] Started() => Inspect("{{.Id}} {{.State.StartedAt}}");

    private string[] Versions() => Containers().Select(container => Require(["exec", container, "cat", "/app/version"]).Trim()).ToArray();

    private string[] Inspect(string format) => Require(["inspect", "--format", format, .. Containers()]).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private string Sql(string query)
    {
        var environment = EnvGenerator.Parse(File.ReadAllText(Path.Combine(Target, ".env")));
        var container = Require(["ps", "--quiet", "--filter", "label=com.docker.compose.project=" + _project, "--filter", "label=com.docker.compose.service=postgres"]).Trim();

        return Require(["exec", container, "psql", "-U", environment["DB_USERNAME"], "-d", environment["DB_NAME"], "-XAtc", query]).Trim();
    }

    private void Remove(string[] list, string[] remove)
    {
        var found = Docker(list).StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToArray();

        if (found.Length > 0) Docker([.. remove, .. found]);
    }

    private string Require(string[] arguments)
    {
        var result = Docker(arguments);
        result.Succeeded.Should().BeTrue(result.StandardError);

        return result.StandardOutput;
    }

    private ProcessResult Docker(string[] arguments) => _runner.Run(
        new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true }, TimeSpan.FromMinutes(3), CancellationToken.None);
}
