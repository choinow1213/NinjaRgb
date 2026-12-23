namespace NinjaRgb;

public sealed record KeyDefinition(string Id, string Label, double X, double Y, double Width, int[] LedSlots)
{
    public double CenterX => X + Width / 2.0;
}

public static class KeyboardLayout
{
    /// <summary>
    /// Converts a matrix (col, row) coordinate from Report 0x09 into the verified
    /// LED buffer slot in Report 0x0B (+1 offset verified on Zeb-Max Ninja 61).
    /// </summary>
    private static int Slot(int col, int row) => col * 6 + row + 1;

    /// <summary>
    /// Exact 61-key ANSI 60% layout for the Zebronics Zeb-Max Ninja 61.
    /// Total width = 15.0 key units, 5 rows.
    /// </summary>
    public static IReadOnlyList<KeyDefinition> CreateNinja61()
    {
        var keys = new List<KeyDefinition>(61);

        // Row 0 (Hardware matrix row = 1): Esc, 1..0, -, =, Backspace
        double x = 0;
        double y = 0;
        keys.Add(new("Esc", "ESC", x, y, 1.0, [Slot(0, 1)])); x += 1.0;
        string[] row1Labels = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "="];
        for (int i = 0; i < row1Labels.Length; i++)
        {
            keys.Add(new(row1Labels[i], row1Labels[i], x, y, 1.0, [Slot(i + 1, 1)]));
            x += 1.0;
        }
        keys.Add(new("Backspace", "BACK", x, y, 2.0, [Slot(13, 1)]));

        // Row 1 (Hardware matrix row = 2): Tab, Q..P, [, ], \
        x = 0;
        y = 1.0;
        keys.Add(new("Tab", "TAB", x, y, 1.5, [Slot(0, 2)])); x += 1.5;
        string[] row2Labels = ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]"];
        for (int i = 0; i < row2Labels.Length; i++)
        {
            keys.Add(new(row2Labels[i], row2Labels[i], x, y, 1.0, [Slot(i + 1, 2)]));
            x += 1.0;
        }
        keys.Add(new("Backslash", "\\", x, y, 1.5, [Slot(13, 2)]));

        // Row 2 (Hardware matrix row = 3): Caps, A..L, ;, ', Enter
        x = 0;
        y = 2.0;
        keys.Add(new("Caps", "CAPS", x, y, 1.75, [Slot(0, 3)])); x += 1.75;
        string[] row3Labels = ["A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'"];
        for (int i = 0; i < row3Labels.Length; i++)
        {
            keys.Add(new(row3Labels[i], row3Labels[i], x, y, 1.0, [Slot(i + 1, 3)]));
            x += 1.0;
        }
        keys.Add(new("Enter", "ENTER", x, y, 2.25, [Slot(13, 3), Slot(12, 3)]));

        // Row 3 (Hardware matrix row = 4): LShift, Z..M, ,, ., /, RShift
        x = 0;
        y = 3.0;
        keys.Add(new("LShift", "SHIFT", x, y, 2.25, [Slot(0, 4)])); x += 2.25;
        string[] row4Labels = ["Z", "X", "C", "V", "B", "N", "M", ",", ".", "/"];
        for (int i = 0; i < row4Labels.Length; i++)
        {
            keys.Add(new(row4Labels[i], row4Labels[i], x, y, 1.0, [Slot(i + 1, 4)]));
            x += 1.0;
        }
        keys.Add(new("RShift", "SHIFT", x, y, 2.75, [Slot(13, 4)]));

        // Row 4 (Hardware matrix row = 5): LCtrl, Win, LAlt, Space, RAlt, Menu, RCtrl, Fn
        x = 0;
        y = 4.0;
        keys.Add(new("LCtrl", "CTRL", x, y, 1.25, [Slot(0, 5)])); x += 1.25;
        keys.Add(new("LWin", "WIN", x, y, 1.25, [Slot(1, 5)])); x += 1.25;
        keys.Add(new("LAlt", "ALT", x, y, 1.25, [Slot(2, 5)])); x += 1.25;
        keys.Add(new("Space", "SPACE", x, y, 6.25, [Slot(5, 5)])); x += 6.25;
        keys.Add(new("RAlt", "ALT", x, y, 1.25, [Slot(8, 5)])); x += 1.25;
        keys.Add(new("Menu", "MENU", x, y, 1.25, [Slot(9, 5)])); x += 1.25;
        keys.Add(new("RCtrl", "CTRL", x, y, 1.25, [Slot(10, 5)])); x += 1.25;
        // Include unused bottom-row columns 11..13 so Fn always illuminates across Ninja 61/61W revisions
        keys.Add(new("Fn", "FN", x, y, 1.25, [Slot(11, 5), Slot(12, 5), Slot(13, 5)]));

        return keys;
    }
}
