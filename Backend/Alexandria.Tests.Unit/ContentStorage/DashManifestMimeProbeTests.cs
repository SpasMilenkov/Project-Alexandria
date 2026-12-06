using Alexandria.Services.Storage.Content.Mime;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Alexandria.Tests.Unit.ContentStorage;

public class DashManifestMimeProbeTests(ITestOutputHelper output)
{
    private const string Body =
        "<MPD xmlns=\"urn:mpeg:dash:schema:mpd:2011\" type=\"static\" mediaPresentationDuration=\"PT10S\" " +
        "profiles=\"urn:mpeg:dash:profile:isoff-on-demand:2011\"><Period><AdaptationSet mimeType=\"video/mp4\">" +
        "<Representation id=\"1\" bandwidth=\"1000\"><BaseURL>http://127.0.0.1:9/x.mp4</BaseURL>" +
        "</Representation></AdaptationSet></Period></MPD>\n";

    [Theory]
    [InlineData("clip.mp4", true, "video/mp4")]
    [InlineData("clip.mp4", false, "video/mp4")]
    [InlineData("clip.mp4", true, null)]
    [InlineData("clip.mkv", false, "video/x-matroska")]
    [InlineData("song.mp3", true, "audio/mpeg")]
    [InlineData("clip.mpd", true, "application/dash+xml")]
    [InlineData("clip", false, "video/mp4")]
    public void Resolves_dash_manifest(string fileName, bool withDeclaration, string? declared)
    {
        var text = withDeclaration ? "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + Body : Body;
        var header = System.Text.Encoding.UTF8.GetBytes(text);
        var sniffer = new MimeDetectiveSniffer(NullLogger<MimeDetectiveSniffer>.Instance);
        var resolver = new MimeTypeResolver(sniffer);

        var result = resolver.Resolve(fileName, header, declared);

        output.WriteLine($"{fileName} decl={withDeclaration} declared={declared} -> {result.MimeType} ({result.Source}, sniffed {result.Sniffed})");
    }
}
