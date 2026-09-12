using System.Windows.Media;
using Clipwell.Core;

namespace Clipwell.UI;

/// <summary>Card header colours — the same values as the macOS build so the two
/// apps are recognisably one product.</summary>
internal static class KindBrushes
{
    private static readonly SolidColorBrush Text = Frozen(0x7D, 0x82, 0x8C);
    private static readonly SolidColorBrush Link = Frozen(0xED, 0x4F, 0x45);
    private static readonly SolidColorBrush Image = Frozen(0x8C, 0x66, 0xD9);
    private static readonly SolidColorBrush File = Frozen(0x45, 0x8C, 0xF7);
    private static readonly SolidColorBrush Color = Frozen(0x33, 0xA6, 0x8C);

    public static SolidColorBrush For(ClipboardItemKind kind) => kind switch
    {
        ClipboardItemKind.Link => Link,
        ClipboardItemKind.Image => Image,
        ClipboardItemKind.File => File,
        ClipboardItemKind.Color => Color,
        _ => Text,
    };

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
