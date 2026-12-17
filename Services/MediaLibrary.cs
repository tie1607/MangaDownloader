using System.IO;
using System.Text.RegularExpressions;

namespace MangaDownloader.Services;

/// <summary>
/// Một file media đã tải về máy (video hoặc audio).
/// Tên file do yt-dlp đặt: "Tên [id] [chất lượng].ext" nên đọc được thông tin từ đó.
/// </summary>
public sealed class MediaItem
{
    private static readonly Regex NameRegex =
        new(@"^(?<title>.*?)\s*\[(?<id>[^\]]+)\]\s*\[(?<quality>[^\]]+)\](?<rest>.*)$",
            RegexOptions.Compiled);

    public string Path { get; init; } = "";
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Title { get; init; } = "";
    public string MediaId { get; init; } = "";
    public string Quality { get; init; } = "";
    public DateTime Modified { get; init; }
    public long Size { get; init; }

    /// <summary>
    /// Ảnh bìa đi kèm: file cùng tên với đuôi ảnh (do yt-dlp ghi ra khi tải).
    /// Trống nếu chưa có ảnh bìa.
    /// </summary>
    public string ThumbnailPath
    {
        get
        {
            var baseName = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(Path) ?? "",
                System.IO.Path.GetFileNameWithoutExtension(Path));

            foreach (var ext in ThumbnailExtensions)
            {
                var candidate = baseName + ext;
                if (File.Exists(candidate))
                    return candidate;
            }

            return "";
        }
    }

    public bool HasThumbnail => ThumbnailPath.Length > 0;

    // WPF chỉ đọc được các đuôi này (không hỗ trợ webp).
    private static readonly string[] ThumbnailExtensions =
        { ".jpg", ".jpeg", ".png" };

    public bool IsAudio => Quality.StartsWith("audio", StringComparison.OrdinalIgnoreCase);

    /// <summary>Độ phân giải đọc từ nhãn chất lượng, ví dụ "1080p60" -> 1080.</summary>
    public int Resolution
    {
        get
        {
            var m = Regex.Match(Quality, @"(\d{3,4})p");
            return m.Success && int.TryParse(m.Groups[1].Value, out var value) ? value : 0;
        }
    }

    public string SizeText => FormatSize(Size);
    public string DateText => Modified.ToString("dd/MM/yyyy HH:mm");
    public string KindText => IsAudio ? "Âm thanh" : Resolution > 0 ? $"Video {Quality}" : "Video";
    public string DetailText => $"{KindText} · {SizeText} · {DateText}";

    public static MediaItem FromFile(string path)
    {
        var fileName = System.IO.Path.GetFileNameWithoutExtension(path);
        var match = NameRegex.Match(fileName);

        var info = new FileInfo(path);

        return new MediaItem
        {
            Path = path,
            Title = match.Success ? match.Groups["title"].Value.Trim() : fileName,
            MediaId = match.Success ? match.Groups["id"].Value : "",
            Quality = match.Success ? match.Groups["quality"].Value : "",
            Modified = info.LastWriteTime,
            Size = info.Length
        };
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }
}

/// <summary>Quét thư mục tải để liệt kê media đã có (không cần database).</summary>
public static class MediaLibrary
{
    private static readonly string[] MediaExtensions =
        { ".mp4", ".mkv", ".webm", ".mov", ".avi", ".flv", ".m4a", ".mp3", ".opus", ".ogg", ".wav", ".aac" };

    public static List<MediaItem> Scan(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return new List<MediaItem>();

        return Directory
            .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => MediaExtensions.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))
            .Select(MediaItem.FromFile)
            .OrderByDescending(x => x.Modified)
            .ToList();
    }
}
