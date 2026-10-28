namespace Thock.Input;

static class KeyMap
{
    /// <summary>
    /// Rough horizontal position of a key on a standard layout, from -1 (left edge) to 1
    /// (right edge), taken from its set-1 scan code so it works for any keyboard language.
    /// </summary>
    public static float Pan(int scanCode, bool extended)
    {
        if (extended)
            return scanCode switch
            {
                0x1D or 0x38 => .4f,        // right Ctrl / Alt
                0x5B => -.6f,               // left Win
                0x5C or 0x5D => .5f,        // right Win, Menu
                0x1C or 0x35 => .95f,       // numpad Enter, numpad /
                _ => .75f,                  // arrows and the navigation cluster
            };

        return scanCode switch
        {
            0x01 or 0x29 => -.95f,                                   // Esc, `
            >= 0x02 and <= 0x0E => Spread(scanCode - 0x02, 13, -.85f, .9f),   // 1 … Backspace
            0x0F => -.9f,                                            // Tab
            >= 0x10 and <= 0x1B => Spread(scanCode - 0x10, 12, -.7f, .7f),    // Q … ]
            0x2B => .85f,                                            // \
            0x3A => -.92f,                                           // Caps Lock
            >= 0x1E and <= 0x28 => Spread(scanCode - 0x1E, 11, -.65f, .65f),  // A … '
            0x1C => .85f,                                            // Enter
            0x2A => -.88f,                                           // left Shift
            >= 0x2C and <= 0x35 => Spread(scanCode - 0x2C, 10, -.6f, .6f),    // Z … /
            0x36 => .8f,                                             // right Shift
            0x1D => -.9f,                                            // left Ctrl
            0x38 => -.4f,                                            // left Alt
            0x39 => 0f,                                              // Space
            >= 0x3B and <= 0x44 => Spread(scanCode - 0x3B, 10, -.75f, .6f),   // F1 … F10
            0x57 => .7f,                                             // F11
            0x58 => .8f,                                             // F12
            >= 0x47 and <= 0x53 => .95f,                             // numpad
            _ => 0f,
        };
    }

    static float Spread(int index, int count, float from, float to) => from + (to - from) * index / (count - 1);
}
