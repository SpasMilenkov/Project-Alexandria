// Adapted from SeekableS3Stream 1.0.3, https://github.com/mlhpdx/seekable-s3-stream
//
// MIT License
//
// Copyright (c) 2021 Lee Harding (mlhpdx)
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using Amazon.S3;
using Amazon.S3.Model;

namespace Alexandria.Services.Storage.Content;

/// <summary>
/// Reads a stored object at any position without downloading all of it. Content arrives in pages,
/// and the most recently used ones stay in memory.
/// </summary>
internal sealed class SeekableS3Stream(IAmazonS3 s3) : Stream
{
    // Least recently used first
    private readonly List<(long Index, byte[] Bytes)> _pages = [];
    private long _position;

    public required string Bucket { get; init; }
    public required string Key { get; init; }
    public required string ETag { get; init; }
    public required long ObjectLength { get; init; }
    public int PageSize { get; init; } = 128 * 1024;
    public int MaxPages { get; init; } = 12;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => ObjectLength;

    public override long Position
    {
        get => _position;
        set => Seek(value, SeekOrigin.Begin);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    // libvips only reads synchronously and the S3 client is async only, so this has to block
    public override int Read(Span<byte> buffer)
    {
        var read = 0;

        while (read < buffer.Length && _position + read < Length)
        {
            var position = _position + read;
            var page = FindPage(position / PageSize)
                       ?? LoadPageAsync(position / PageSize, CancellationToken.None).GetAwaiter().GetResult();

            read += CopyFromPage(page, position, buffer[read..]);
        }

        _position += read;
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = 0;

        while (read < buffer.Length && _position + read < Length)
        {
            var position = _position + read;
            var page = FindPage(position / PageSize)
                       ?? await LoadPageAsync(position / PageSize, cancellationToken).ConfigureAwait(false);

            read += CopyFromPage(page, position, buffer.Span[read..]);
        }

        _position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null)
        };

        if (target < 0 || target > Length)
            throw new InvalidOperationException($"Position {target} is outside the object's {Length} bytes.");

        return _position = target;
    }

    public override void Flush()
    {
        // Some readers flush any stream they are given, and a read-only one has nothing to write
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private byte[]? FindPage(long index)
    {
        var found = _pages.FindIndex(page => page.Index == index);
        if (found < 0)
            return null;

        var page = _pages[found];
        _pages.RemoveAt(found);
        _pages.Add(page);

        return page.Bytes;
    }

    private async Task<byte[]> LoadPageAsync(long index, CancellationToken ct)
    {
        var start = index * PageSize;
        var bytes = new byte[Math.Min(PageSize, Length - start)];

        var request = new GetObjectRequest
        {
            BucketName = Bucket,
            Key = Key,
            // Pages from two versions of an object must never be mixed
            EtagToMatch = ETag,
            ByteRange = new ByteRange(start, start + bytes.Length - 1)
        };

        using var response = await s3.GetObjectAsync(request, ct).ConfigureAwait(false);
        await response.ResponseStream.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);

        // Only a complete page is kept, or a failed download would later be read as zeros
        if (_pages.Count >= MaxPages)
            _pages.RemoveAt(0);

        _pages.Add((index, bytes));
        return bytes;
    }

    private int CopyFromPage(byte[] page, long position, Span<byte> destination)
    {
        var available = page.AsSpan((int)(position % PageSize));
        var count = Math.Min(available.Length, destination.Length);

        available[..count].CopyTo(destination);
        return count;
    }
}
