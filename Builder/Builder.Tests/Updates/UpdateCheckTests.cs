using AwesomeAssertions;
using Builder.Configuration;
using Builder.Docker;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Configuration;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class UpdateCheckTests : IDisposable
{
    private const string Template = "volumes: [postgres_18_local_data:/var/lib/postgresql]";

    private readonly ConfigurationArtifactFixture _fixture = new();
    private readonly string _release = Directory.CreateTempSubdirectory("builder-check-").FullName;
    private readonly FakeUpdateDocker _docker = new([]);
    private readonly FakePgBackRestDocker _database = new();
    private readonly FakeStack _stack;

    public UpdateCheckTests()
    {
        _stack = new FakeStack(_docker) { Services = ["postgres", "api"] };
        _fixture.Context.Config.ProjectName = "alexandria-established";
        WriteTemplate(Template);
        AddMigration("20261201000000_Latest");
        File.WriteAllText(Path.Combine(_release, "Source", "CHANGELOG.md"), "## 0.2.0\n- New\n\n## 0.1.0\n- Old\n");
    }

    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_release, recursive: true);
    }

    [Fact]
    public void Run_olderInstallation_findsWhatTheUpdateNeeds()
    {
        Install("0.1.0");
        AddMigration("20261215000000_Newer");

        var plan = Run();

        plan.Installed.Label.Should().Be("0.1.0");
        plan.Volumes.Should().Equal("db", "queue");
        plan.Migrations.Should().Be(1);
        plan.Notes.Should().Contain("- New").And.NotContain("- Old");

        // The garage image is not built here, so it is not kept.
        plan.NeededBytes.Should().Be(1000 + 5 * 100 + 2_000_000_000);
    }

    [Theory]
    [InlineData("0.2.0", "already installed")]
    [InlineData("0.3.0", "newer than this Builder")]
    public void Run_nothingToUpdate_isRefused(string installed, string reason)
    {
        Install(installed);

        Refuse().WithMessage($"*{reason}*");
    }

    [Fact]
    public void Run_databaseChangedByANewerVersion_isRefused()
    {
        Install("0.1.0");
        _database.Migration = "20270101000000_Future";

        Refuse().WithMessage("*20270101000000_Future*");
    }

    [Fact]
    public void Run_otherPostgresMajor_isRefused()
    {
        Install("0.1.0");
        WriteTemplate(Template.Replace("18", "19"));

        Refuse().WithMessage("*another major version of Postgres*");
    }

    [Fact]
    public void Run_serviceDown_isRefusedAndNamed()
    {
        Install("0.1.0");
        _stack.Statuses = [new ContainerStatus("postgres", "postgres", "running", "healthy", null), new ContainerStatus("api", "api", "exited", "", 1)];

        Refuse().WithMessage("*not fully running*api: exited*");
    }

    [Fact]
    public void Run_previousUpdatesCopies_countAsFreeSpace()
    {
        Install("0.1.0");
        _docker.Free = 5000;
        new UpdateFolder(_fixture.Target).Save(new UpdateRecord
        {
            Phase = UpdatePhase.Finished, Project = "p", From = "0.0.9", To = "0.1.0", StartedAt = DateTimeOffset.UnixEpoch, Services = [],
            HelperImage = "image", Volumes = [new KeptVolume { Name = "db", KeptAs = "db-before-0.1.0" }],
        });

        Run().FreeBytes.Should().Be(6000);
    }

    // Going back does not bring Garage's data along, because it is as large as the library. A new
    // version could change how that data is stored, so raising it needs its own way back first.
    [Fact]
    public void GarageVersion_isTheOneGoingBackWasDesignedFor()
    {
        var template = Path.Combine(AppContext.BaseDirectory, "Templates", "Local", "docker-compose", "storage.yml.template");

        File.ReadAllText(template).Should().Contain("dxflrs/garage:v2.2.0");
    }

    private AwesomeAssertions.Specialized.ExceptionAssertions<UpdateException> Refuse() => ((Action)(() => Run())).Should().Throw<UpdateException>();

    private UpdatePlan Run() => new UpdateCheck(_stack, _docker, _database).Run(_fixture.Target,
        new ReleaseFolder { Folder = _release, Label = "0.2.0", Number = new Version(0, 2, 0), Commit = "abc" }, FakeBackupDocker.Local, CancellationToken.None);

    private void Install(string version)
    {
        var config = _fixture.Resolve();
        config.InstallerVersion = version;
        _fixture.Generate(config);
    }

    private void WriteTemplate(string content)
    {
        var folder = Path.Combine(_release, "Templates", "Local", "docker-compose");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "storage.yml.template"), content);
    }

    private void AddMigration(string name)
    {
        var folder = Path.Combine(_release, "Source", "Backend", "Alexandria.Data", "Migrations");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name + ".cs"), string.Empty);
    }
}
