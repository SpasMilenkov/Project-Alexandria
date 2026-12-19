using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Builder.Updates.Services;

// Another version's Builder that takes over this terminal. This one waits for it and passes on how it
// ended, so whoever started it sees a single program.
public sealed class BuilderHandover(string executable, IReadOnlyList<string> arguments)
{
    private const int HangUp = 1;
    private const int Terminate = 15;

    public string Executable => executable;
    public IReadOnlyList<string> Arguments => arguments;

    // Ctrl+C reaches both programs. A request to end, or a terminal that was opened only for this one and
    // is closed, may reach only this one. Hearing of it twice does no harm.
    public int Run(TextWriter errors)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception("It did not start.");
            using var ending = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal => PassOn(process, signal, Terminate));
            using var closing = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal => PassOn(process, signal, HangUp));
            process.WaitForExit();

            return process.ExitCode;
        }
        catch (Win32Exception error)
        {
            errors.WriteLine($"{executable} could not be started: {error.Message}");

            return 1;
        }
    }

    private void PassOn(Process process, PosixSignalContext received, int signal)
    {
        received.Cancel = true;

        if (!process.HasExited && Kill(process.Id, signal) != 0) Trace.TraceWarning($"{executable} could not be asked to end.");
    }

    [DllImport("libc.so.6", EntryPoint = "kill")]
    private static extern int Kill(int process, int signal);
}
