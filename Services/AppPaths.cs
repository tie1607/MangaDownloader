using System.IO;

namespace MangaDownloader.Services;

/// <summary>
/// Đường dẫn dùng chung cho bản portable.
/// Ưu tiên thư mục chứa exe; nếu không ghi được (USB read-only, Program Files...)
/// thì rơi về %LOCALAPPDATA%\MangaDownloader.
/// </summary>
public static class AppPaths
{
    private static readonly Lazy<string> _dataDirectory = new(ResolveDataDirectory);

    /// <summary>Thư mục chứa exe (hoặc thư mục chạy app).</summary>
    public static string AppDirectory { get; } = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    /// <summary>Thư mục ghi được: cạnh exe nếu có quyền, ngược lại LocalAppData.</summary>
    public static string DataDirectory => _dataDirectory.Value;

    /// <summary>App đang chạy từ ổ USB/ổ ngoài hay không.</summary>
    public static bool IsPortableDrive { get; } = DetectRemovable();

    private static string ResolveDataDirectory()
    {
        try
        {
            var probe = Path.Combine(AppDirectory, ".write_probe");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return AppDirectory;
        }
        catch
        {
            var fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MangaDownloader");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    private static bool DetectRemovable()
    {
        try
        {
            var root = Path.GetPathRoot(AppDirectory);
            if (string.IsNullOrEmpty(root))
                return false;

            return new DriveInfo(root).DriveType is DriveType.Removable or DriveType.Network;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Thư mục tải mặc định cho một loại nội dung.
    /// Chạy từ USB -> lưu ngay cạnh exe; chạy từ ổ thường -> Downloads\...
    /// </summary>
    public static string DefaultDownloadFolder(string category)
    {
        if (IsPortableDrive)
            return Path.Combine(AppDirectory, "downloads", category);

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            category);
    }

    /// <summary>Danh sách thư mục gợi ý cho ComboBox chọn nơi lưu.</summary>
    public static IReadOnlyList<string> SuggestedDownloadFolders(string category)
    {
        var list = new List<string>
        {
            Path.Combine(AppDirectory, "downloads", category),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                category),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                category),
        };

        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
