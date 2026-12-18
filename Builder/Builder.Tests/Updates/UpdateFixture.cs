using System.Diagnostics;
using AwesomeAssertions;
using Builder.AudioModels;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Catalog;
using Builder.Common;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Network;
using Builder.SystemCheck;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Configuration;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using NSubstitute;

namespace Builder.Tests.Updates;

// An installation of 0.1.0 with real settings files, and a release next to it. Only Docker, systemd
// and the network are stand-ins.
internal sealed class UpdateFixture : IDisposable
{
    public const string Project = "alexandria-established";

    private readonly ConfigurationArtifactFixture _fixture = new();
    private readonly string _root = Directory.CreateTempSubdirectory("builder-update-").FullName;

    public UpdateFixture()
    {
        Docker = new FakeUpdateDocker(Steps);
        Stack = new FakeStack(Docker);
        Checker.IsPortAvailable(Arg.Any<int>()).Returns(true);
        Install();
        Before = ReadSettings();
        Folder = new UpdateFolder(Target);

        var folders = new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work"), FreeBytes = _ => long.MaxValue };
        var schedule = new BackupSchedule(Systemd(), UnitFolder, ["/old/Builder"]);
        var backups = new UpdateBackups(Backups, new RegularBackup(Backups), new DatabaseBackup(new FakeBackupDocker(), folders, TimeProvider.System),
            folders, schedule, new BackupStatusReporter(Backups, schedule, TimeProvider.System), Docker);
        Update = new AlexandriaUpdate(_fixture.Service, Stack, Docker, backups, Checker, Substitute.For<IInstallationModelPreparation>(), Https,
            new ServerStart(Docker, TimeProvider.System) { PollInterval = TimeSpan.Zero }, TimeProvider.System);
    }

    public List<string> Steps { get; } = [];
    public bool SystemdFails { get; set; }
    public FakeUpdateDocker Docker { get; }
    public FakeStack Stack { get; }
    public FakePgBackRestDocker Backups { get; } = new();
    public ISystemChecker Checker { get; } = Substitute.For<ISystemChecker>();
    public IHttpsEndpointVerifier Https { get; } = Substitute.For<IHttpsEndpointVerifier>();
    public AlexandriaUpdate Update { get; }
    public UpdateFolder Folder { get; }
    public IReadOnlyDictionary<string, string> Before { get; }
    public InstallationContext Context => _fixture.Context;
    public ICredentialService Credentials => _fixture.Credentials;
    public string Target => _fixture.Target;
    public string UnitFolder => Path.Combine(_root, "units");

    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    public UpdatePlan Plan(string version = "0.2.0")
    {
        var saved = InstallationLoader.ReadSaved(Target);
        var release = Release(version);
        _fixture.Context.SourceRoot = release.Source;
        InstallationLoader.Resolve(_fixture.Context, _fixture.Credentials, Stack);
        Stack.Services = ServiceCatalog.Resolve(_fixture.Context.Features).ServiceIds.ToArray();

        return new UpdatePlan
        {
            Release = release,
            Installed = new InstalledVersion { Label = saved.InstallerVersion, Number = new Version(0, 1, 0) },
            Database = FakeBackupDocker.Local with { ContainerId = "postgres-1", Project = Project },
            Containers = Docker.Containers.ToArray(),
            Volumes = ["db", "queue"],
            Migrations = 0,
            NeededBytes = 10,
            FreeBytes = 100,
            Notes = [],
        };
    }

    public ReleaseFolder Release(string version)
    {
        var folder = Path.Combine(_root, "download-" + version);
        var source = Path.Combine(folder, "Source", "rabbitmq");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(Path.Combine(folder, "Templates", "Local"));
        File.WriteAllText(Path.Combine(folder, "Builder"), "binary");

        foreach (var file in new[] { "definitions.template.json", "rabbitmq.template.conf" })
        {
            File.Copy(Path.Combine(ConfigurationArtifactFixture.FindRepositoryRoot(), "rabbitmq", file), Path.Combine(source, file), overwrite: true);
        }

        return new ReleaseFolder { Folder = folder, Label = version, Number = Version.Parse(version), Commit = "abc123" };
    }

    private void Install()
    {
        var context = _fixture.Context;
        context.Config.ProjectName = Project;
        var config = _fixture.Resolve();
        config.InstallerVersion = "0.1.0";

        foreach (var key in GarageCredentialsFileParser.ToEnvValues(new GarageCredentialSet("a", "b", "c", "d", "e", "f")))
        {
            config.EnvironmentValues[key.Key] = key.Value;
        }

        _fixture.Generate(config);
        config.Stage = "complete";
        _fixture.Service.SaveConfiguration(config, Target);
        context.Config = new InstallationConfig { Features = new FeatureSelection(), InstallPath = Target, SourceRoot = config.SourceRoot };
        InstallationLoader.Load(context);
    }

    public Dictionary<string, string> ReadSettings() => SettingsFiles.Paths.Where(path => File.Exists(Path.Combine(Target, path)))
        .ToDictionary(path => path, path => File.ReadAllText(Path.Combine(Target, path)));

    public void SetUpRegularBackups() =>
        Backups.Settings = new BackupSettings { Stanza = "alexandria-local", LocalEncrypted = false, S3 = false, SetUpAt = DateTimeOffset.UnixEpoch };

    public void InstallTimer()
    {
        new BackupSchedule(Systemd(), UnitFolder, ["/old/Builder"]).Install(Project, new TimeOnly(3, 0), CancellationToken.None);
        Steps.Clear();
    }

    private IProcessRunner Systemd()
    {
        var runner = Substitute.For<IProcessRunner>();
        runner.Run(Arg.Any<ProcessStartInfo>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>(), Arg.Any<Action<string>?>(), Arg.Any<Action<string>?>(), Arg.Any<bool>())
            .Returns(call =>
            {
                var arguments = call.Arg<ProcessStartInfo>().ArgumentList;

                if (arguments.Count > 1 && arguments[1] is "stop" or "start") Steps.Add("systemctl " + arguments[1]);

                if (SystemdFails) return new ProcessResult(1, string.Empty, "Failed to connect to bus");

                return arguments.Contains("is-active") ? new ProcessResult(3, "inactive\n", string.Empty) : new ProcessResult(0, string.Empty, string.Empty);
            });

        return runner;
    }
}
