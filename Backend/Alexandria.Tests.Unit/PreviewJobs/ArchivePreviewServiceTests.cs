using System.IO.Compression;
using System.Text.Json;
using Alexandria.Services.Preview.Archives;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.PreviewJobs;

public class ArchivePreviewServiceTests
{
    private static ArchivePreviewService CreateSut() => new();

    private static MemoryStream Zip(int files, int directories = 0)
    {
        var stream = new MemoryStream();

        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var i = 0; i < directories; i++)
                zip.CreateEntry($"dir-with-a-longish-name-{i}/");

            for (var i = 0; i < files; i++)
                zip.CreateEntry($"folder/file-{i}.txt", CompressionLevel.NoCompression);
        }

        stream.Position = 0;
        return stream;
    }

    private static JsonElement Parse(string? json) => JsonDocument.Parse(json!).RootElement;

    [Fact]
    public async Task GenerateArchivePreviewAsync_smallArchive_listsEveryFile()
    {
        var (json, _) = await CreateSut().GenerateArchivePreviewAsync(
            Zip(files: 3, directories: 2), "a.zip", TestContext.Current.CancellationToken);

        var preview = Parse(json);
        preview.GetProperty("FileName").GetString().Should().Be("a.zip");
        preview.GetProperty("Truncated").GetBoolean().Should().BeFalse();
        preview.GetProperty("Entries").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task GenerateArchivePreviewAsync_moreThanTwoHundredFiles_listsTwoHundredAndFlagsTheRest()
    {
        var (json, _) = await CreateSut().GenerateArchivePreviewAsync(
            Zip(files: 250), "a.zip", TestContext.Current.CancellationToken);

        var preview = Parse(json);
        preview.GetProperty("Truncated").GetBoolean().Should().BeTrue();
        preview.GetProperty("Entries").GetArrayLength().Should().Be(200);
    }

    [Fact]
    public async Task GenerateArchivePreviewAsync_directoriesBeforeTheFiles_stopsAtTheEntryCap()
    {
        var (json, _) = await CreateSut().GenerateArchivePreviewAsync(
            Zip(files: 1, directories: 5_000), "a.zip", TestContext.Current.CancellationToken);

        var preview = Parse(json);
        preview.GetProperty("Truncated").GetBoolean().Should().BeTrue();
        preview.GetProperty("Entries").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GenerateArchivePreviewAsync_exactlyTwoHundredFiles_isNotTruncated()
    {
        var (json, _) = await CreateSut().GenerateArchivePreviewAsync(
            Zip(files: 200), "a.zip", TestContext.Current.CancellationToken);

        var preview = Parse(json);
        preview.GetProperty("Truncated").GetBoolean().Should().BeFalse();
        preview.GetProperty("Entries").GetArrayLength().Should().Be(200);
    }
}
