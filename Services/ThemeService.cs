using System.Windows;
using System.Windows.Media;

namespace MangaDownloader.Services;

/// <summary>
/// Đổi theme Sáng/Tối lúc chạy bằng cách thay các brush trong tài nguyên ứng dụng.
/// Giao diện dùng DynamicResource nên tự cập nhật ngay.
/// </summary>
public static class ThemeService
{
    public const string Light = "Light";
    public const string Dark = "Dark";

    private static readonly Dictionary<string, (Color Light, Color Dark)> Palette = new()
    {
        // Nền & bề mặt
        ["WindowBackgroundBrush"] = (Hex("#FFFFFF"), Hex("#0F1117")),
        ["CardBackground"] = (Hex("#FFFFFF"), Hex("#181C24")),
        ["CardBackgroundHover"] = (Hex("#F2F4F7"), Hex("#1E232C")),
        ["InputBackground"] = (Hex("#F7F8FA"), Hex("#101319")),
        ["BorderBrushDark"] = (Hex("#E2E5EA"), Hex("#2A303B")),
        ["BorderHoverBrush"] = (Hex("#D5DAE1"), Hex("#4A5160")),

        // Màu nhấn
        ["PrimaryBrush"] = (Hex("#F28C28"), Hex("#F28C28")),
        ["PrimaryHoverBrush"] = (Hex("#FF9D3D"), Hex("#FF9D3D")),
        ["AccentSoftBrush"] = (Hex("#FFF3E6"), Hex("#33261A")),
        ["DangerBrush"] = (Hex("#D9534F"), Hex("#8D3745")),
        ["SuccessBrush"] = (Hex("#2E9E6B"), Hex("#45C486")),

        // Chữ
        ["TextPrimary"] = (Hex("#1F2329"), Hex("#F4F4F5")),
        ["TextSecondary"] = (Hex("#6B7280"), Hex("#9AA3B4")),

        // Control phụ
        ["SurfaceButtonBrush"] = (Hex("#F1F3F6"), Hex("#252A34")),
        ["SurfaceButtonHoverBrush"] = (Hex("#E4E8EE"), Hex("#323945")),
        ["ScrollThumbBrush"] = (Hex("#C4CAD3"), Hex("#3A4150")),
        ["ProgressTrackBrush"] = (Hex("#E9ECF1"), Hex("#292E38")),
        ["RowAltBrush"] = (Hex("#F8F9FB"), Hex("#1D222A")),
        ["LogBackgroundBrush"] = (Hex("#F7F8FA"), Hex("#11141A")),
        ["LogForegroundBrush"] = (Hex("#3A4150"), Hex("#C7CDD8")),
    };

    private static readonly Dictionary<string, (Color Light, Color Dark)> Glass = new()
    {
        // Độ trong suốt đủ mờ ở cả nền sáng lẫn nền tối.
        ["SidebarGlassTop"] = (Hex("#A6FFFFFF"), Hex("#A620252E")),
        ["SidebarGlassBottom"] = (Hex("#80ECF0F5"), Hex("#73181C24")),
    };

    public static bool IsDark { get; private set; }

    public static void Apply(string? theme)
    {
        IsDark = string.Equals(theme, Dark, StringComparison.OrdinalIgnoreCase);

        var resources = Application.Current?.Resources;

        if (resources is null)
            return;

        foreach (var (key, colors) in Palette)
            resources[key] = FrozenBrush(IsDark ? colors.Dark : colors.Light);

        resources["SidebarGlassBrush"] = CreateGlassBrush();
    }

    private static Brush CreateGlassBrush()
    {
        var (topLight, topDark) = Glass["SidebarGlassTop"];
        var (bottomLight, bottomDark) = Glass["SidebarGlassBottom"];

        var brush = new LinearGradientBrush(
            IsDark ? topDark : topLight,
            IsDark ? bottomDark : bottomLight,
            new Point(0, 0),
            new Point(0, 1));

        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
