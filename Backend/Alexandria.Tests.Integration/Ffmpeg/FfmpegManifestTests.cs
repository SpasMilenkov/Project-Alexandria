using System.Text;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.Ffmpeg;

/// <summary>
/// A playlist or manifest uploaded under a media name is stored as video, because a generic XML
/// or text sniff never beats the extension, so it reaches the media and transcode workers. ffmpeg
/// picks its demuxer from the bytes, and these formats ask it to open further URLs. The shipped
/// ffmpeg refuses those opens by its own defaults, with no flag from us. These tests fail when a
/// new ffmpeg build starts following them onto the network.
/// </summary>
public class FfmpegManifestTests(WorkerFfmpegFixture fixture) : IClassFixture<WorkerFfmpegFixture>
{
    // The tcp protocol logs this before every connect at verbose level and above. The control
    // test proves it still does, so its absence below means no connection was tried.
    private const string ConnectionAttempt = "Starting connection attempt";

    // Port 9 on loopback refuses at once, so a build that does follow the URL fails fast.
    private const string Target = "http://127.0.0.1:9/segment.mp4";

    // The scratch names each worker gives its download: a GUID with a MIME-derived extension in
    // the media worker, and a bare "source" in the transcode worker.
    private const string MediaInput = "/tmp/worker-scratch/0b6a1c52-2f0e-4d43-9a57-5c1f3e8d7a10.mp4";
    private const string TranscodeInput = "/tmp/2d9f4e61-7c3b-4a08-b1e5-93a6d0c2f874/source";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, string, string> Cases()
    {
        var data = new TheoryData<string, string, string, string>();

        foreach (var (worker, input) in Inputs())
        {
            foreach (var manifest in new[] { "dash", "hls", "concat" })
            {
                data.Add(worker, input, manifest, "ffprobe");
                data.Add(worker, input, manifest, "ffmpeg");
            }
        }

        return data;
    }

    public static TheoryData<string, string> Workers()
    {
        var data = new TheoryData<string, string>();

        foreach (var (worker, input) in Inputs())
            data.Add(worker, input);

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Manifest_disguised_as_media_never_opens_a_connection(
        string worker, string input, string manifest, string tool)
    {
        var stderr = await RunAsync(worker, input, Manifest(manifest), tool, []);

        stderr.Should().NotContain(ConnectionAttempt,
            "{0} in {1} followed a {2} manifest onto the network:\n{3}", tool, worker, manifest, stderr);
    }

    [Theory]
    [MemberData(nameof(Workers))]
    public async Task Control_dash_manifest_connects_when_the_protocols_are_allowed(string worker, string input)
    {
        var stderr = await RunAsync(worker, input, Manifest("dash"), "ffprobe",
            ["-protocol_whitelist", "file,http,tcp"]);

        stderr.Should().Contain(ConnectionAttempt,
            "the connection marker must still appear when a fetch really happens, or the other tests prove nothing:\n{0}",
            stderr);
    }

    private static IEnumerable<(string Worker, string Input)> Inputs() =>
    [
        (WorkerFfmpegFixture.MediaWorker, MediaInput),
        (WorkerFfmpegFixture.TranscodeWorker, TranscodeInput)
    ];

    private async Task<string> RunAsync(
        string worker, string input, string manifest, string tool, string[] inputOptions)
    {
        var container = fixture.Container(worker);
        await container.CopyAsync(Encoding.UTF8.GetBytes(manifest), input, ct: Ct);

        List<string> command = tool == "ffprobe"
            ? ["ffprobe", "-hide_banner", "-v", "debug", .. inputOptions, input]
            : ["ffmpeg", "-hide_banner", "-nostdin", "-v", "debug", .. inputOptions, "-i", input, "-f", "null", "-"];

        var result = await container.ExecAsync(command, Ct);

        return result.Stderr;
    }

    private static string Manifest(string kind) => kind switch
    {
        "dash" => $"""
                   <?xml version="1.0" encoding="UTF-8"?>
                   <MPD xmlns="urn:mpeg:dash:schema:mpd:2011" type="static" mediaPresentationDuration="PT10S" minBufferTime="PT2S" profiles="urn:mpeg:dash:profile:isoff-on-demand:2011">
                     <Period>
                       <AdaptationSet mimeType="video/mp4">
                         <Representation id="1" bandwidth="1000" width="320" height="240" codecs="avc1.42c00d">
                           <BaseURL>{Target}</BaseURL>
                         </Representation>
                       </AdaptationSet>
                     </Period>
                   </MPD>
                   """,
        "hls" => $"""
                  #EXTM3U
                  #EXT-X-TARGETDURATION:10
                  #EXT-X-MEDIA-SEQUENCE:0
                  #EXTINF:10.0,
                  {Target}
                  #EXT-X-ENDLIST
                  """,
        "concat" => $"""
                     ffconcat version 1.0
                     file {Target}
                     """,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };
}
