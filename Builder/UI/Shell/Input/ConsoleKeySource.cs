namespace Builder.UI.Shell.Input;

public sealed class ConsoleKeySource : IKeySource
{
    public static readonly ConsoleKeySource Instance = new();

    public bool Waiting => Console.KeyAvailable;

    public ConsoleKeyInfo Wait() => Console.ReadKey(intercept: true);

    public ConsoleKeyInfo Wait(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = Poll();

            if (key.HasValue)
            {
                return key.Value;
            }

            cancellationToken.WaitHandle.WaitOne(10);
        }
    }

    public ConsoleKeyInfo? Poll()
    {
        return Waiting ? Console.ReadKey(intercept: true) : null;
    }
}
