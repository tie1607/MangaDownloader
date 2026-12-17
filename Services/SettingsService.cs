using System.IO;
using System.Text.Json;

namespace MangaDownloader.Services;

/// <summary>Cài đặt được lưu vào settings.json cạnh exe để mang theo USB.</summary>
public sealed class AppSettings
{
    public string MangaFolder { get; set; } = AppPaths.DefaultDownloadFolder("Manga");
    public string VideoFolder { get; set; } = AppPaths.DefaultDownloadFolder("Vid");
    public string SourceId { get; set; } = "truyenqq";
    public bool AutoUpdateYtDlp { get; set; } = true;

    /// <summary>Chế độ xem CBZ: true = cuộn dọc, false = từng trang.</summary>
    public bool ScrollMode { get; set; }

    /// <summary>Mức thu/phóng trang truyện (1 = 100%, 0 = vừa khung).</summary>
    public double ZoomLevel { get; set; } = 1;

    /// <summary>Khóa kích cỡ trang: giữ nguyên mức zoom, không tự thu vừa khung.</summary>
    public bool LockZoom { get; set; }

    /// <summary>Theme giao diện: "Light" hoặc "Dark".</summary>
    public string Theme { get; set; } = "Light";

    /// <summary>Salt (base64) dùng để băm PIN. Trống = PIN mặc định.</summary>
    public string PinSalt { get; set; } = "";

    /// <summary>Hash PIN (base64). Trống = PIN mặc định.</summary>
    public string PinHash { get; set; } = "";
}

/// <summary>Đọc/ghi settings.json trong thư mục dữ liệu (cạnh exe nếu ghi được).</summary>
public static class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string FilePath { get; } = Path.Combine(AppPaths.DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings is not null)
                    return settings;
            }
        }
        catch
        {
            // File hỏng thì dùng mặc định.
        }

        return new AppSettings();
    }

    /// <summary>Khóa ghi file: tab Manga và tab Video có thể lưu cùng lúc.</summary>
    private static readonly object SaveLock = new();

    public static void Save(AppSettings settings)
    {
        lock (SaveLock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
            }
            catch
            {
                // Không ghi được thì bỏ qua, app vẫn chạy.
            }
        }
    }
}
