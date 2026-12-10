using System.Text;
using Spectre.Console;

namespace Builder.UI.Shell;

// Copies through the terminal itself (OSC 52) instead of a clipboard program, so over SSH the
// text lands on the machine in front of the user, not on the server. Terminals that do not
// allow it ignore the request, and there is no way to ask whether it worked.
public static class TerminalClipboard
{
    public static void Copy(string text) => Write(Sequence(text));

    // An empty copy, so a secret does not stay on the clipboard once it is no longer needed.
    public static void Clear() => Write(Sequence(string.Empty));

    internal static string Sequence(string text) => $"\u001b]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\u0007";

    private static void Write(string sequence)
    {
        if (!AnsiConsole.Profile.Capabilities.Ansi) return;

        var writer = AnsiConsole.Profile.Out.Writer;
        writer.Write(sequence);
        writer.Flush();
    }
}
