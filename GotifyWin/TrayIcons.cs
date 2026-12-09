using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace GotifyWin;

/// <summary>
/// Icons built from the embedded logo. The tray icon carries a status dot:
/// none when connected, amber while connecting, red when offline; greyed out when paused.
/// Each state also has an <see cref="TrayIconSet.Unread"/> variant with a larger red dot top-right,
/// shown while toasts are still waiting in Action Center.
/// </summary>
internal static class TrayIcons
{
    private const int Size = 32;
    private static readonly Color UnreadColor = Color.FromArgb(0xFF, 0x17, 0x44);

    public static readonly Icon App = LoadAppIcon();
    public static readonly TrayIconSet Connected = MakeSet(dot: null);
    public static readonly TrayIconSet Connecting = MakeSet(Color.FromArgb(0xF5, 0x9E, 0x0B));
    public static readonly TrayIconSet Offline = MakeSet(Color.FromArgb(0xE5, 0x39, 0x35));
    public static readonly TrayIconSet Paused = MakeSet(dot: null, greyscale: true);

    private static TrayIconSet MakeSet(Color? dot, bool greyscale = false) =>
        new(Make(dot, greyscale, unread: false), Make(dot, greyscale, unread: true));

    private static Stream Resource(string name) =>
        typeof(TrayIcons).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing embedded resource {name}");

    private static Icon LoadAppIcon()
    {
        using var s = Resource("app.ico");
        return new Icon(s);
    }

    private static Icon Make(Color? dot, bool greyscale, bool unread)
    {
        using var logoStream = Resource("logo.png");
        using var logo = Image.FromStream(logoStream);
        using var bmp = new Bitmap(Size, Size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var dest = new Rectangle(0, 0, Size, Size);
            if (greyscale)
            {
                using var attrs = new ImageAttributes();
                attrs.SetColorMatrix(new ColorMatrix(
                [
                    [0.30f, 0.30f, 0.30f, 0, 0],
                    [0.59f, 0.59f, 0.59f, 0, 0],
                    [0.11f, 0.11f, 0.11f, 0, 0],
                    [0, 0, 0, 0.6f, 0],
                    [0, 0, 0, 0, 1],
                ]));
                g.DrawImage(logo, dest, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, attrs);
            }
            else
            {
                g.DrawImage(logo, dest);
            }

            if (dot is { } color)
            {
                const int d = 13;
                var r = new Rectangle(Size - d - 1, Size - d - 1, d, d);
                using var fill = new SolidBrush(color);
                using var border = new Pen(Color.White, 2);
                g.FillEllipse(fill, r);
                g.DrawEllipse(border, r);
            }

            if (unread)
            {
                const int d = 17;
                var r = new Rectangle(Size - d - 1, 1, d, d);
                using var fill = new SolidBrush(UnreadColor);
                using var border = new Pen(Color.White, 2);
                g.FillEllipse(fill, r);
                g.DrawEllipse(border, r);
            }
        }
        // The handle lives for the whole process; these icons are created once.
        return Icon.FromHandle(bmp.GetHicon());
    }
}

/// <summary>A tray state's icon, without and with the unread dot.</summary>
internal sealed record TrayIconSet(Icon Normal, Icon Unread);
