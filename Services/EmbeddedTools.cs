using System.IO;
using System.Reflection;

namespace MangaDownloader.Services;

/// <summary>
/// Trích các tool nhúng trong exe (yt-dlp, ffmpeg...) ra thư mục local khi khởi động.
/// Nhờ vậy chỉ cần gửi 1 file exe duy nhất là đủ tính năng.
/// </summary>
public static class EmbeddedTools
{
    private static readonly string[] ToolNames = { "yt-dlp.exe", "ffmpeg.exe", "ffprobe.exe" };

    private static readonly Lazy<string> _toolsDirectory = new(Extract);

    public static string ToolsDirectory => _toolsDirectory.Value;

    private static string Extract()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var baseDir = AppPaths.DataDirectory;

        // Thư mục con theo "chữ ký" của bản tool nhúng (tổng độ dài resource).
        // Khi cập nhật tool trong project, chữ ký đổi -> giải nén bản mới.
        var signature = GetEmbeddedSignature(assembly);
        var target = Path.Combine(baseDir, "tools", signature);
        Directory.CreateDirectory(target);

        foreach (var name in ToolNames)
        {
            var resourceName = $"MangaDownloader.tools.{name}";
            var output = Path.Combine(target, name);

            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
                continue;

            // Thư mục đã gắn với phiên bản tool nhúng, nên file có sẵn là bản đúng
            // (hoặc bản mới hơn do yt-dlp -U cập nhật) -> không ghi đè.
            if (File.Exists(output) && new FileInfo(output).Length > 0)
                continue;

            using var file = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None);
            stream.CopyTo(file);
        }

        return target;
    }

    private static string GetEmbeddedSignature(Assembly assembly)
    {
        long total = 0;
        foreach (var name in ToolNames)
        {
            using var stream = assembly.GetManifestResourceStream($"MangaDownloader.tools.{name}");
            total += stream?.Length ?? 0;
        }

        return total == 0 ? "external" : total.ToString("x");
    }
}
