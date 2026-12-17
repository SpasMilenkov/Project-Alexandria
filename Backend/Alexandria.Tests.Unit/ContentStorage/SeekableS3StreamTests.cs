using Alexandria.Services.Storage.Content;
using Amazon.S3;
using Amazon.S3.Model;
using AwesomeAssertions;
using NSubstitute;

namespace Alexandria.Tests.Unit.ContentStorage;

public class SeekableS3StreamTests
{
    private const int PageSize = 10;

    // 35 bytes, none of them zero: three full pages and a half one
    private static readonly byte[] Content = Enumerable.Range(1, 35).Select(n => (byte)n).ToArray();

    private readonly IAmazonS3 _s3 = Substitute.For<IAmazonS3>();
    private readonly List<GetObjectRequest> _requests = [];
    private Func<GetObjectRequest, byte[]> _respond = Slice;

    public SeekableS3StreamTests()
    {
        _s3.GetObjectAsync(Arg.Any<GetObjectRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            call.Arg<CancellationToken>().ThrowIfCancellationRequested();

            var request = call.Arg<GetObjectRequest>();
            _requests.Add(request);
            return new GetObjectResponse { ResponseStream = new MemoryStream(_respond(request)) };
        });
    }

    private static byte[] Slice(GetObjectRequest request) =>
        Content[(int)request.ByteRange.Start..(int)Math.Min(request.ByteRange.End + 1, Content.Length)];

    private SeekableS3Stream CreateSut(int maxPages = 12) => new(_s3)
    {
        Bucket = "files",
        Key = "content/ab",
        ETag = "etag",
        ObjectLength = Content.Length,
        PageSize = PageSize,
        MaxPages = maxPages
    };

    private void FailFirstRequest()
    {
        var failed = false;
        _respond = request =>
        {
            if (failed)
                return Slice(request);

            failed = true;
            throw new AmazonS3Exception("storage is down");
        };
    }

    private static Task<int> ReadAsync(Stream stream, byte[] buffer, bool isAsync)
    {
        if (isAsync)
            return stream.ReadAsync(buffer, TestContext.Current.CancellationToken).AsTask();

        return Task.FromResult(stream.Read(buffer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_acrossPages_returnsAllContent(bool isAsync)
    {
        await using var sut = CreateSut();
        var buffer = new byte[100];

        var read = await ReadAsync(sut, buffer, isAsync);

        read.Should().Be(Content.Length);
        buffer[..read].Should().Equal(Content);
        sut.Position.Should().Be(Content.Length);
        (await ReadAsync(sut, buffer, isAsync)).Should().Be(0);
    }

    [Fact]
    public async Task Read_acrossPages_requestsEachByteOnceFromTheSameVersion()
    {
        await using var sut = CreateSut();

        await ReadAsync(sut, new byte[100], isAsync: true);

        _requests.Select(r => (r.ByteRange.Start, r.ByteRange.End))
            .Should().Equal((0, 9), (10, 19), (20, 29), (30, 34));
        _requests.Should().OnlyContain(r => r.BucketName == "files" && r.Key == "content/ab" && r.EtagToMatch == "etag");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_retriedAfterAFailedPage_returnsContentNotZeros(bool isAsync)
    {
        FailFirstRequest();
        await using var sut = CreateSut();
        var buffer = new byte[5];

        var act = () => ReadAsync(sut, buffer, isAsync);

        await act.Should().ThrowAsync<AmazonS3Exception>();
        sut.Position.Should().Be(0);
        (await act()).Should().Be(5);
        buffer.Should().Equal(Content[..5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_shortResponse_throwsInsteadOfLooping(bool isAsync)
    {
        _respond = request => Slice(request)[..3];
        await using var sut = CreateSut();

        var act = () => ReadAsync(sut, new byte[5], isAsync);

        await act.Should().ThrowAsync<EndOfStreamException>();
    }

    [Fact]
    public async Task Read_moreThanMaxPages_dropsTheLeastRecentlyUsedPage()
    {
        await using var sut = CreateSut(maxPages: 2);

        // Page 0 is used again before page 2 needs room, so page 1 is the one to go
        foreach (var page in new[] { 0, 1, 0, 2, 0, 1 })
        {
            sut.Position = page * PageSize;
            sut.ReadByte().Should().Be(Content[page * PageSize]);
        }

        _requests.Select(r => r.ByteRange.Start / PageSize).Should().Equal(0, 1, 2, 1);
    }

    [Fact]
    public async Task ReadAsync_cancelled_throwsOperationCanceled()
    {
        await using var sut = CreateSut();

        var act = async () => await sut.ReadAsync(new byte[5], new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(12, SeekOrigin.Begin, 12)]
    [InlineData(-2, SeekOrigin.Current, 3)]
    [InlineData(-4, SeekOrigin.End, 31)]
    public async Task Seek_insideTheObject_readsFromThere(long offset, SeekOrigin origin, int expected)
    {
        await using var sut = CreateSut();
        sut.Position = 5;

        sut.Seek(offset, origin).Should().Be(expected);

        sut.ReadByte().Should().Be(Content[expected]);
    }

    [Theory]
    [InlineData(-1, SeekOrigin.Begin)]
    [InlineData(1, SeekOrigin.End)]
    public async Task Seek_outsideTheObject_throwsAndStaysPut(long offset, SeekOrigin origin)
    {
        await using var sut = CreateSut();
        sut.Position = 5;

        var act = () => sut.Seek(offset, origin);

        act.Should().Throw<InvalidOperationException>();
        sut.Position.Should().Be(5);
    }
}
