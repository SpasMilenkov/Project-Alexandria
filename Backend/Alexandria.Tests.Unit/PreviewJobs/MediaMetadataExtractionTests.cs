using System.Text.Json;
using Alexandria.Services.Preview.Media;
using Alexandria.Services.Preview.Media.Dto;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.PreviewJobs;

public class MediaMetadataExtractionTests
{
    [Theory]
    [InlineData("title", "artist", "album", "date", "genre")]
    [InlineData("TITLE", "ARTIST", "ALBUM", "DATE", "GENRE")]
    [InlineData("Title", "aRtIsT", "Album", "Date", "Genre")]
    public void MapMetadata_flacTagCasing_extractsDescriptiveFields(
        string titleKey,
        string artistKey,
        string albumKey,
        string dateKey,
        string genreKey)
    {
        var output = $$"""
            {
                "streams": [{ "codec_name": "flac", "codec_type": "audio" }],
                "format": {
                    "format_name": "flac",
                    "duration": "1.000000",
                    "size": "20480",
                    "bit_rate": "163840",
                    "tags": {
                        "{{titleKey}}": "FLAC Test Title",
                        "{{artistKey}}": "FLAC Test Artist",
                        "{{albumKey}}": "FLAC Test Album",
                        "{{dateKey}}": "2024-09-15",
                        "{{genreKey}}": "Rock"
                    }
                }
            }
            """;
        var probeData = JsonSerializer.Deserialize<FFprobeOutput>(output)!;

        var metadata = MediaPreviewService.MapMetadata(probeData);

        metadata.Title.Should().Be("FLAC Test Title");
        metadata.Artist.Should().Be("FLAC Test Artist");
        metadata.Album.Should().Be("FLAC Test Album");
        metadata.Year.Should().Be("2024-09-15");
        metadata.Genre.Should().Be("Rock");

        metadata.FormatName.Should().Be("flac");
        metadata.AudioCodec.Should().Be("flac");
        metadata.HasAudio.Should().BeTrue();
        metadata.HasVideo.Should().BeFalse();
        metadata.FileSize.Should().Be(20480);
    }

    [Theory]
    [InlineData("""{ "codec_type": "audio", "tags": { "TITLE": "Song", "GENRE": "Techno" } }""", "Song", "Techno")]
    [InlineData("""
        { "codec_type": "video", "disposition": { "attached_pic": 1 } },
        { "codec_type": "audio", "tags": { "title": "Song", "genre": "Techno" } }
        """, "Song", "Techno")]
    [InlineData("""
        { "codec_type": "video" },
        { "codec_type": "audio", "tags": { "title": "Commentary" } }
        """, null, null)]
    public void MapMetadata_tagsOnTheAudioStream_areUsedForAudioFilesOnly(
        string streams, string? title, string? genre)
    {
        var probeData = JsonSerializer.Deserialize<FFprobeOutput>(
            $$"""{ "streams": [{{streams}}], "format": { "format_name": "ogg" } }""")!;

        var metadata = MediaPreviewService.MapMetadata(probeData);

        metadata.Title.Should().Be(title);
        metadata.Genre.Should().Be(genre);
    }

    [Fact]
    public void MapMetadata_fileTags_winOverStreamTags()
    {
        var probeData = JsonSerializer.Deserialize<FFprobeOutput>("""
            {
                "streams": [{ "codec_type": "audio", "tags": { "title": "Stream", "genre": "Techno" } }],
                "format": { "tags": { "TITLE": "File" } }
            }
            """)!;

        var metadata = MediaPreviewService.MapMetadata(probeData);

        metadata.Title.Should().Be("File");
        metadata.Genre.Should().Be("Techno");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public void MapMetadata_noTags_leavesDescriptiveFieldsEmpty(string tags)
    {
        var output = $$"""
            {
                "streams": [{ "codec_name": "flac", "codec_type": "audio" }],
                "format": { "format_name": "flac", "tags": {{tags}} }
            }
            """;
        var probeData = JsonSerializer.Deserialize<FFprobeOutput>(output)!;

        var metadata = MediaPreviewService.MapMetadata(probeData);

        metadata.Title.Should().BeNull();
        metadata.Artist.Should().BeNull();
        metadata.Album.Should().BeNull();
        metadata.Year.Should().BeNull();
        metadata.Genre.Should().BeNull();
        metadata.HasAudio.Should().BeTrue();
    }
}
