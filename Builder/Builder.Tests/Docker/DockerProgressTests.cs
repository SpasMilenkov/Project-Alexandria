using AwesomeAssertions;
using Builder.Docker;

namespace Builder.Tests.Docker;

public sealed class DockerProgressTests
{
    private readonly DockerProgress _progress = new();

    [Fact]
    public void Read_layerDownload_belongsToTheImageThatNamedTheStep()
    {
        Read("#11 [api build  1/21] FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:3c6a",
            "#11 sha256:0593 45.20MB / 80.10MB 0.1s",
            "#11 sha256:cbf4 608kB / 608kB done");

        _progress.Images.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Name = "api", Step = "1/21", Activity = "base image dotnet/sdk:10.0", Amount = "46 / 81 MB", Done = false });
    }

    // Images that start from the same base wait for one download
    [Fact]
    public void Read_sharedStep_movesEveryImageOn()
    {
        Read("#6 [api build 1/4] FROM docker.io/library/alpine:3.24",
            "#6 [worker 1/2] FROM docker.io/library/alpine:3.24",
            "#6 sha256:0593 1MB / 4MB 0.1s");

        _progress.Images.Select(image => (image.Name, image.Step, image.Amount)).Should()
            .Equal(("api", "1/4", "1.0 / 4.0 MB"), ("worker", "1/2", "1.0 / 4.0 MB"));
    }

    [Fact]
    public void Read_savedImage_isDone()
    {
        Read(" Image test-api Building ", " Image test-worker Building ",
            "#9 [api] exporting to image", "#9 writing image sha256:9ad4 done", "#9 DONE 0.1s",
            "#14 [api] resolving provenance for metadata file", "#14 DONE 0.2s");

        _progress.Total.Should().Be(2);
        _progress.Images.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "api", Activity = "built", Done = true });
    }

    [Fact]
    public void Read_commandOutput_namesTheImage()
    {
        Read("#7 [frontend build 4/9] RUN --mount=type=cache,target=/store pnpm install").Should().Equal([null]);
        Read("#7 12.273 resolved 1200", "#7 ERROR: exit code: 1", "#7 DONE 13.0s")
            .Should().Equal("frontend: resolved 1200", "frontend: ERROR: exit code: 1", null);
        _progress.Images[0].Activity.Should().Be("pnpm install");
    }

    [Theory]
    [InlineData(" Image postgres:18.1 Pulling ", " Image postgres:18.1 Pulled ")]
    [InlineData(" postgres:18.1 Pulling ", " postgres:18.1 Pulled ")]
    public void Read_pull_countsTheLayersOfAllImages(string pulling, string pulled)
    {
        Read(" api Skipped No image to be pulled", pulling, " 4f55086f7dd0 Pulling fs layer 0B", " 4f55086f7dd0 Downloading 2.5MB",
            " 4f55086f7dd0 Downloading 22.5MB", " 4f55086f7dd0 Download complete 0B", " 9a3f489abe7a Downloading [==>   ]  1.5MB/3MB")
            .Should().AllSatisfy(line => line.Should().BeNull());
        _progress.Downloaded.Should().Be("24 MB");

        Read(pulled);
        _progress.Images.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = "postgres:18.1", Done = true });
    }

    [Fact]
    public void Read_otherOutput_isPassedOn()
    {
        Read(" Container test-api-1 Started ", "", "failed to solve: exit code: 1").Should().Equal("Container test-api-1 Started", null, "failed to solve: exit code: 1");
    }

    private string?[] Read(params string[] lines) => lines.Select(_progress.Read).ToArray();
}
