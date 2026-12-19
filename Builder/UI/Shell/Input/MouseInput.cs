namespace Builder.UI.Shell.Input;

// What the left button or the wheel did, in cells counted from the window's top left corner
internal readonly record struct MouseInput
{
    private const int ButtonBits = 3;
    private const int MotionBit = 32;
    private const int WheelBit = 64;

    public required MouseKind Kind { get; init; }
    public required int Column { get; init; }
    public required int Row { get; init; }

    // A report reads "button;column;row" with cells counted from 1. Null when it does not.
    public static MouseInput? Parse(string report, bool released)
    {
        var parts = report.Split(';');

        if (parts.Length != 3 || !int.TryParse(parts[0], out var button) || !int.TryParse(parts[1], out var column) ||
            !int.TryParse(parts[2], out var row))
        {
            return null;
        }

        return new MouseInput { Kind = KindOf(button, released), Column = column - 1, Row = row - 1 };
    }

    private static MouseKind KindOf(int button, bool released)
    {
        var number = button & ButtonBits;

        if ((button & WheelBit) != 0)
        {
            return number switch
            {
                0 => MouseKind.WheelUp,
                1 => MouseKind.WheelDown,
                _ => MouseKind.Other,
            };
        }

        if (number != 0) return MouseKind.Other;
        if (released) return MouseKind.Release;

        return (button & MotionBit) != 0 ? MouseKind.Drag : MouseKind.Press;
    }
}
