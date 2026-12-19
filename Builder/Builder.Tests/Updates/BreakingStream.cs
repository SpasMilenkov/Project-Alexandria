namespace Builder.Tests.Updates;

// Gives a few bytes, then goes wrong like a connection: cut off, or silent until the reader gives up.
internal sealed class BreakingStream(bool silent) : MemoryStream(new byte[100])
{
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var count = await base.ReadAsync(buffer, cancellationToken);

        if (count > 0) return count;

        if (silent) await Task.Delay(Timeout.Infinite, cancellationToken);

        throw new IOException("The connection was reset");
    }
}
