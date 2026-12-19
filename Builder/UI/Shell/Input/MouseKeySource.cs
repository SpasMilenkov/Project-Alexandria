using System.Diagnostics;
using System.Text;

namespace Builder.UI.Shell.Input;

// Takes the terminal's mouse reports out of the keys, so screens only ever see keys. The console
// hands a report over as Escape followed by its characters, "[<button;column;rowM", with a small
// m at the end when the button was let go. The handler can answer with a key to pass on.
internal sealed class MouseKeySource(IKeySource inner, Func<MouseInput, ConsoleKeyInfo?> onMouse) : IKeySource
{
    // A report arrives in one piece, so an Escape with nothing behind it was the key
    private static readonly TimeSpan EscapeWait = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan ReportWait = TimeSpan.FromMilliseconds(100);

    // Read ahead but not part of a report; the next key is on top
    private readonly Stack<ConsoleKeyInfo> _unread = new();

    // Whether the terminal was asked for reports. Without them every key passes straight through.
    public bool Enabled { get; set; }

    public bool Waiting => _unread.Count > 0 || inner.Waiting;

    public ConsoleKeyInfo Wait()
    {
        while (true)
        {
            var next = _unread.TryPop(out var unread) ? unread : inner.Wait();

            if (WithoutReport(next) is { } key) return key;
        }
    }

    public ConsoleKeyInfo? Poll()
    {
        while ((_unread.TryPop(out var unread) ? unread : inner.Poll()) is { } next)
        {
            if (WithoutReport(next) is { } key) return key;
        }

        return null;
    }

    private ConsoleKeyInfo? WithoutReport(ConsoleKeyInfo key)
    {
        if (!Enabled || key.KeyChar != '\u001b') return key;

        if (Next(EscapeWait) is not { } bracket) return key;

        if (bracket.KeyChar != '[')
        {
            _unread.Push(bracket);

            return key;
        }

        var mark = Next(ReportWait);

        if (mark is { KeyChar: '<' }) return ReadReport();

        if (mark is { } other) _unread.Push(other);

        _unread.Push(bracket);

        return key;
    }

    private ConsoleKeyInfo? ReadReport()
    {
        var report = new StringBuilder();

        while (Next(ReportWait) is { } part)
        {
            if (part.KeyChar is 'M' or 'm')
            {
                return MouseInput.Parse(report.ToString(), part.KeyChar == 'm') is { } mouse ? onMouse(mouse) : null;
            }

            if (!char.IsAsciiDigit(part.KeyChar) && part.KeyChar != ';')
            {
                // Cut off; dropped, so its digits do not end up in a text field
                _unread.Push(part);

                return null;
            }

            report.Append(part.KeyChar);
        }

        return null;
    }

    private ConsoleKeyInfo? Next(TimeSpan wait)
    {
        if (_unread.TryPop(out var unread)) return unread;

        var started = Stopwatch.GetTimestamp();

        while (true)
        {
            if (inner.Poll() is { } key) return key;
            if (Stopwatch.GetElapsedTime(started) >= wait) return null;

            Thread.Sleep(1);
        }
    }
}
