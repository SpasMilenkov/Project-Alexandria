using Builder.Configuration;
using Builder.Docker;
using Builder.Storage;

namespace Builder.Tests.Updates;

// Compose for the update tests. Shares its steps with the fake Docker, and remembers which files
// each command would have read.
internal sealed class FakeStack(FakeUpdateDocker docker) : IDockerService
{
    private string? _composeFolder;
    private CancellationToken _token;

    public IReadOnlyList<string> Services { get; set; } = [];
    public IReadOnlyList<ContainerStatus>? Statuses { get; set; }
    public List<string> BuiltFrom { get; } = [];

    public void Configure(InstallationConfig config, CancellationToken cancellationToken = default) => _token = cancellationToken;

    public void UseComposeFiles(string? folder) => _composeFolder = folder;

    public void VerifyInstallationOwnership(string target, InstallationConfig config, Action<string>? onOutput = null) { }

    public bool ComposeBuild(string workingDirectory, Action<string>? onOutput = null)
    {
        BuiltFrom.Add(File.ReadAllText(Path.Combine(_composeFolder ?? workingDirectory, "docker-compose.yml")));

        return Step("build");
    }

    public bool ComposePullImages(string workingDirectory, Action<string>? onOutput = null) => Step("pull");

    public bool ComposeUpCore(string workingDirectory, Action<string>? onOutput = null)
    {
        File.WriteAllText(Path.Combine(workingDirectory, "init-output", StorageCapacityReceipt.FileName), "10000000000\n");

        return Step("start infrastructure");
    }

    public bool ComposeUpApi(string target, Action<string>? onOutput = null) => Step("start api");

    public bool ComposeUpAll(string workingDirectory, Action<string>? onOutput = null) => Step("start all");

    public bool ComposeUpWithout(string target, string service, Action<string>? onOutput = null) => Step("start without " + service);

    public bool ComposeUpAsWritten(string target, Action<string>? onOutput = null) => Step("start as written");

    public bool CheckWebServer(string target, Action<string>? onOutput = null) => Step("check web server");

    public bool ComposeDown(string workingDirectory) => throw new NotSupportedException("An update never takes the stack down.");

    public bool WaitForHealthy(string workingDirectory, TimeSpan timeout, IReadOnlyCollection<string> oneShotContainers,
        Action<IReadOnlyList<string>>? onPoll = null) => true;

    public List<string> GetContainerStatuses(string workingDirectory, Action<string>? onOutput = null) => [];

    public bool ValidateConfiguration(string target, Action<string>? onOutput = null) => Step("validate");

    public IReadOnlyList<string> GetExpectedServices(string target, Action<string>? onOutput = null) => Services;

    public IReadOnlyList<ContainerStatus> GetServiceStatuses(string target, Action<string>? onOutput = null) =>
        Statuses ?? Services.Select(service => service is "garage-init" or "rabbitmq-config"
            ? new ContainerStatus(service, service, "exited", string.Empty, 0)
            : new ContainerStatus(service, service, "running", string.Empty, null)).ToArray();

    public bool WaitForServices(string target, IReadOnlyCollection<string> expectedServices, TimeSpan timeout,
        IReadOnlyCollection<string> oneShotServices, Action<IReadOnlyList<ContainerStatus>>? onPoll = null, Action<string>? onOutput = null) =>
        Step($"wait for {expectedServices.Count}");

    public bool WaitForMonitoring(string target, TimeSpan timeout, Action<string>? onOutput = null) => Step("wait for monitoring");

    private bool Step(string step)
    {
        docker.Record(step, _token);

        return true;
    }
}
