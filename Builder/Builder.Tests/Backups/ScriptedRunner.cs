using System.Diagnostics;
using AwesomeAssertions;
using Builder.Common;

namespace Builder.Tests.Backups;

// Answers docker commands without running them, and keeps their arguments.
internal sealed class ScriptedRunner(Func<List<string>, ProcessResult> answer) : IProcessRunner
{
    public List<List<string>> Commands { get; } = [];

    public ProcessResult Run(ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken,
        Action<string>? onStandardOutput = null, Action<string>? onStandardError = null, bool captureOutput = true)
    {
        // Without its own session, Ctrl+C would also end the commands that put things back
        startInfo.FileName.Should().Be("setsid");
        startInfo.ArgumentList[0].Should().Be("docker");
        Commands.Add([.. startInfo.ArgumentList.Skip(1)]);

        return answer(Commands[^1]);
    }
}
