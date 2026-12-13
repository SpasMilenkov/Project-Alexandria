using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Builder.UI.Theming;

// Asks the terminal whether its background is light, so a first run starts in a look that reads
// well on it. Null means the terminal did not say, and the dark looks stay the default.
internal static partial class TerminalBackground
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(300);

    public static bool? IsLight()
    {
        if (FromColorFgBg(Environment.GetEnvironmentVariable("COLORFGBG")) is { } hinted) return hinted;

        if (OperatingSystem.IsWindows() || Console.IsInputRedirected || Console.IsOutputRedirected) return null;

        try
        {
            return Query();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            Trace.TraceInformation($"The terminal's background could not be read: {error.Message}");

            return null;
        }
    }

    // rxvt and Konsole name their colors as "foreground;background" palette numbers, where 7 and
    // 15 are the whites
    internal static bool? FromColorFgBg(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        if (!int.TryParse(value.Split(';')[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var background)) return null;

        return background is 7 or 15;
    }

    // The background answer looks like ESC ] 11 ; rgb:ffff/ffff/ffff, with one to four hex digits a
    // channel. A reply without it means the terminal does not tell.
    internal static bool? FromReply(string reply)
    {
        var match = RgbReply().Match(reply);

        if (!match.Success) return null;

        var red = Channel(match.Groups[1].Value);
        var green = Channel(match.Groups[2].Value);
        var blue = Channel(match.Groups[3].Value);

        return 0.2126 * red + 0.7152 * green + 0.0722 * blue > 0.5;
    }

    private static double Channel(string hex) =>
        int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / (Math.Pow(16, hex.Length) - 1);

    private static bool? Query()
    {
        var saved = Stty("-g")?.Trim();

        if (string.IsNullOrEmpty(saved)) return null;

        try
        {
            // No line buffering and no echo, so the answer arrives at once and never shows; each
            // read gives up after a tenth of a second
            if (Stty("-icanon", "-echo", "min", "0", "time", "1") is null) return null;

            using var tty = new FileStream("/dev/tty", FileMode.Open, FileAccess.ReadWrite);

            // Terminals answer in order, and nearly all answer the device-attributes request at
            // the end, so its answer means nothing more is coming
            tty.Write("\u001b]11;?\u001b\\\u001b[c"u8);
            tty.Flush();

            return FromReply(Read(tty));
        }
        finally
        {
            Stty(saved);
        }
    }

    private static string Read(FileStream tty)
    {
        var reply = new StringBuilder();
        var buffer = new byte[256];
        var clock = Stopwatch.StartNew();

        while (clock.Elapsed < Wait && !AttributesReply().IsMatch(reply.ToString()))
        {
            var read = tty.Read(buffer, 0, buffer.Length);

            if (read > 0) reply.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        return reply.ToString();
    }

    private static string? Stty(params string[] arguments)
    {
        var start = new ProcessStartInfo("stty") { RedirectStandardOutput = true, UseShellExecute = false };

        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start);

        if (process is null) return null;

        var output = process.StandardOutput.ReadToEnd();

        if (!process.WaitForExit(2000) || process.ExitCode != 0) return null;

        return output;
    }

    [GeneratedRegex(@"\u001b\]11;rgba?:([0-9a-fA-F]{1,4})/([0-9a-fA-F]{1,4})/([0-9a-fA-F]{1,4})")]
    private static partial Regex RgbReply();

    [GeneratedRegex(@"\u001b\[\?[0-9;]*c")]
    private static partial Regex AttributesReply();
}
