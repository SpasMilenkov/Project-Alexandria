using System.Runtime.InteropServices;

namespace Builder.UI.Shell;

// Ctrl+Z and back: leaving runs before the user gets their shell, returned once the Builder runs on.
internal sealed class Suspension : IDisposable
{
    private const int TerminalStop = 20;

    // The signal reaches the process within this time, if anything is to stop it
    private static readonly TimeSpan StopWait = TimeSpan.FromMilliseconds(50);

    private readonly object _gate = new();
    private readonly Action _leaving;
    private readonly Action _returned;
    private readonly PosixSignalRegistration? _continuing;
    private PosixSignalRegistration? _stopping;
    private bool _disposed;

    public Suspension(Action leaving, Action returned)
    {
        _leaving = leaving;
        _returned = returned;

        if (OperatingSystem.IsWindows()) return;

        _stopping = PosixSignalRegistration.Create(PosixSignal.SIGTSTP, Stop);
        _continuing = PosixSignalRegistration.Create(PosixSignal.SIGCONT, _ => returned());
    }

    // A process that handles this signal is not stopped by it. So it is handed back and sent again,
    // which also leaves the system to ignore it where no shell could bring the Builder back.
    private void Stop(PosixSignalContext signal)
    {
        signal.Cancel = true;

        lock (_gate)
        {
            if (_disposed || OperatingSystem.IsWindows()) return;

            _leaving();
            _stopping?.Dispose();
            _ = Kill(Environment.ProcessId, TerminalStop);
            Thread.Sleep(StopWait);
            _stopping = PosixSignalRegistration.Create(PosixSignal.SIGTSTP, Stop);
            _returned();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _stopping?.Dispose();
        }

        _continuing?.Dispose();
    }

    [DllImport("libc.so.6", EntryPoint = "kill")]
    private static extern int Kill(int process, int signal);
}
