using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.Models;

public sealed record KeyboardLayout(string Name, double Width, double Height, IReadOnlyList<KeyGeometry> Keys)
{
    public override string ToString() => Name;
}

public sealed record KeyGeometry(string Label, PhysicalKey? Key, double X, double Y, double Width, double Height);

internal static class KeyboardLayouts
{
    private const double Unit = 52;
    private const double Gap = 4;

    public static IReadOnlyList<KeyboardLayout> Presets { get; } =
    [
        Build("65%", compact: true, functions: false, numpad: false),
        Build("75%", compact: true, functions: true, numpad: false),
        Build("TKL", compact: false, functions: true, numpad: false),
        Build("96%", compact: true, functions: true, numpad: true),
        Build("Full-Size", compact: false, functions: true, numpad: true)
    ];

    private static readonly IReadOnlyDictionary<PhysicalKey, string> Labels = Presets
        .SelectMany(layout => layout.Keys)
        .Where(key => key.Key.HasValue)
        .DistinctBy(key => key.Key)
        .ToDictionary(key => key.Key!.Value, key => key.Label);

    public static string LabelFor(PhysicalKey key) => Labels.GetValueOrDefault(key) ?? KeyAddress.Format(key);

    /// <summary>True for a key as wide as a letter, which is easy to take off and put back.</summary>
    public static bool IsSmall(KeyGeometry key) => key.Width <= Unit && key.Height <= Unit;

    /// <summary>A label that tells apart keys with the same legend, such as the two Ctrl keys.</summary>
    public static string NameFor(PhysicalKey key) => KeyAddress.Encode(key) switch
    {
        0x1D or 0x38 or 0x15B => $"Left {LabelFor(key)}",
        0x11D or 0x138 or 0x15C => $"Right {LabelFor(key)}",
        0x11C or 0x135 or 0x37 or (>= 0x47 and <= 0x53) => $"Numpad {LabelFor(key)}",
        _ => LabelFor(key)
    };

    private static KeyboardLayout Build(string name, bool compact, bool functions, bool numpad)
    {
        var keys = new List<KeyGeometry>();
        double top = functions ? 1.15 : 0;
        double width = compact ? 16 : 18.35;

        void Add(string label, int scan, double x, double y, double width = 1, double height = 1)
        {
            PhysicalKey? key = scan == 0 ? null : KeyAddress.Decode(scan);
            keys.Add(new KeyGeometry(label, key, x * Unit, y * Unit, width * Unit - Gap, height * Unit - Gap));
        }

        void Row(double y, params (string Label, int Scan, double Width)[] row)
        {
            double x = 0;
            foreach (var (label, scan, span) in row)
            {
                Add(label, scan, x, y, span);
                x += span;
            }
        }

        if (functions)
        {
            Add("Esc", 0x01, 0, 0, height: 0.84);
            for (int index = 0; index < 12; index++)
            {
                double x = compact ? index + 1 : index + 2 + (index / 4) * 0.5;
                int scan = index < 10 ? 0x3B + index : 0x57 + index - 10;
                Add($"F{index + 1}", scan, x, 0, height: 0.84);
            }

            double systemX = compact ? 13 : 15.35;
            Add("PrtSc", 0x137, systemX, 0, height: 0.84);
            Add("ScrLk", 0x46, systemX + 1, 0, height: 0.84);
            Add("Pause", 0, systemX + 2, 0, height: 0.84);
        }

        Row(top,
            functions ? ("` ~", 0x29, 1d) : ("Esc", 0x01, 1d),
            ("1", 0x02, 1), ("2", 0x03, 1), ("3", 0x04, 1), ("4", 0x05, 1), ("5", 0x06, 1),
            ("6", 0x07, 1), ("7", 0x08, 1), ("8", 0x09, 1), ("9", 0x0A, 1), ("0", 0x0B, 1),
            ("−", 0x0C, 1), ("=", 0x0D, 1), ("Backspace", 0x0E, 2));
        Row(top + 1,
            ("Tab", 0x0F, 1.5), ("Q", 0x10, 1), ("W", 0x11, 1), ("E", 0x12, 1),
            ("R", 0x13, 1), ("T", 0x14, 1), ("Y", 0x15, 1), ("U", 0x16, 1),
            ("I", 0x17, 1), ("O", 0x18, 1), ("P", 0x19, 1), ("[", 0x1A, 1),
            ("]", 0x1B, 1), ("\\", 0x2B, 1.5));
        Row(top + 2,
            ("Caps", 0x3A, 1.75), ("A", 0x1E, 1), ("S", 0x1F, 1), ("D", 0x20, 1),
            ("F", 0x21, 1), ("G", 0x22, 1), ("H", 0x23, 1), ("J", 0x24, 1),
            ("K", 0x25, 1), ("L", 0x26, 1), (";", 0x27, 1), ("'", 0x28, 1), ("Enter", 0x1C, 2.25));
        Row(top + 3,
            ("L Shift", 0x2A, 2.25), ("Z", 0x2C, 1), ("X", 0x2D, 1), ("C", 0x2E, 1),
            ("V", 0x2F, 1), ("B", 0x30, 1), ("N", 0x31, 1), ("M", 0x32, 1), (",", 0x33, 1),
            (".", 0x34, 1), ("/", 0x35, 1), ("R Shift", 0x36, compact ? 1.75 : 2.75));

        if (compact)
        {
            Row(top + 4, ("Ctrl", 0x1D, 1.25), ("Win", 0x15B, 1.25), ("Alt", 0x38, 1.25),
                ("Space", 0x39, 6.25), ("Alt", 0x138, 1), ("Fn", 0, 1), ("Ctrl", 0x11D, 1));
            Add("Del", 0x153, 15, top);
            Add("PgUp", 0x149, 15, top + 1);
            Add("PgDn", 0x151, 15, top + 2);
            Add("End", 0x14F, 15, top + 3);
            Add("↑", 0x148, 14, top + 3);
            Add("←", 0x14B, 13, top + 4);
            Add("↓", 0x150, 14, top + 4);
            Add("→", 0x14D, 15, top + 4);
        }
        else
        {
            Row(top + 4, ("Ctrl", 0x1D, 1.25), ("Win", 0x15B, 1.25), ("Alt", 0x38, 1.25),
                ("Space", 0x39, 6.25), ("Alt", 0x138, 1.25), ("Win", 0x15C, 1.25),
                ("Menu", 0x15D, 1.25), ("Ctrl", 0x11D, 1.25));
            Add("Ins", 0x152, 15.35, top);
            Add("Home", 0x147, 16.35, top);
            Add("PgUp", 0x149, 17.35, top);
            Add("Del", 0x153, 15.35, top + 1);
            Add("End", 0x14F, 16.35, top + 1);
            Add("PgDn", 0x151, 17.35, top + 1);
            Add("↑", 0x148, 16.35, top + 3);
            Add("←", 0x14B, 15.35, top + 4);
            Add("↓", 0x150, 16.35, top + 4);
            Add("→", 0x14D, 17.35, top + 4);
        }

        if (numpad)
        {
            double x = width + 0.3;
            Add("Num", 0x145, x, top);
            Add("/", 0x135, x + 1, top);
            Add("*", 0x37, x + 2, top);
            Add("−", 0x4A, x + 3, top);
            Add("7", 0x47, x, top + 1);
            Add("8", 0x48, x + 1, top + 1);
            Add("9", 0x49, x + 2, top + 1);
            Add("+", 0x4E, x + 3, top + 1, height: 2);
            Add("4", 0x4B, x, top + 2);
            Add("5", 0x4C, x + 1, top + 2);
            Add("6", 0x4D, x + 2, top + 2);
            Add("1", 0x4F, x, top + 3);
            Add("2", 0x50, x + 1, top + 3);
            Add("3", 0x51, x + 2, top + 3);
            Add("Enter", 0x11C, x + 3, top + 3, height: 2);
            Add("0", 0x52, x, top + 4, width: 2);
            Add(".", 0x53, x + 2, top + 4);
            width = x + 4;
        }

        return new KeyboardLayout(name, width * Unit - Gap, (top + 5) * Unit - Gap, keys);
    }
}
