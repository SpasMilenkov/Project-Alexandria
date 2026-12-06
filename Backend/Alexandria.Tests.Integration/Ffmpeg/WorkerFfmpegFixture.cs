using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

namespace Alexandria.Tests.Integration.Ffmpeg;

/// <summary>
/// Runs the base stage of each ffmpeg worker's Dockerfile, the stage that installs ffmpeg, so the
/// tests probe the same ffmpeg build a fresh worker image would ship.
/// </summary>
public sealed class WorkerFfmpegFixture : IAsyncLifetime
{
    public const string MediaWorker = "Alexandria.Workers.Media";
    public const string TranscodeWorker = "Alexandria.Workers.MediaTranspilation";

    private readonly Dictionary<string, IContainer> _containers = new();

    public IContainer Container(string worker) => _containers[worker];

    public async ValueTask InitializeAsync()
    {
        var media = StartAsync(MediaWorker);
        var transcode = StartAsync(TranscodeWorker);

        _containers[MediaWorker] = await media;
        _containers[TranscodeWorker] = await transcode;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var container in _containers.Values)
            await container.DisposeAsync();
    }

    private static async Task<IContainer> StartAsync(string worker)
    {
        // The image is kept between runs so Docker's layer cache skips the apt install, which
        // otherwise downloads ffmpeg and its libraries on every run.
        var image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(CommonDirectoryPath.GetSolutionDirectory(), string.Empty)
            .WithDockerfile($"{worker}/Dockerfile")
            .WithTarget("base")
            .WithName($"alexandria-tests/{worker.ToLowerInvariant()}:ffmpeg-base")
            .WithDeleteIfExists(false)
            .WithCleanUp(false)
            .Build();

        await image.CreateAsync();

        var container = new ContainerBuilder(image)
            .WithEntrypoint("sleep", "infinity")
            .WithCleanUp(true)
            .Build();

        await container.StartAsync();

        return container;
    }
}
