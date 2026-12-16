using System.IO;

namespace MangaDownloader.Services;

/// <summary>
/// Tìm các tool (yt-dlp, ffmpeg...).
/// Ưu tiên tool nhúng trong exe (đã giải nén), sau đó thư mục "tools" bên ngoài
/// (cạnh exe hoặc dò ngược lên vài cấp khi chạy từ bin\Debug trong lúc phát triển).
/// </summary>
public static class ToolLocator
{
    public static string? ToolsDirectory { get; } = ResolveToolsDirectory();

    public static string? YtDlpPath => FindTool("yt-dlp.exe");

    public static string? FfmpegPath => FindTool("ffmpeg.exe");

    private static string? ResolveToolsDirectory()
    {
        // 1. Tool nhúng trong exe.
        try
        {
            var embedded = EmbeddedTools.ToolsDirectory;
            if (File.Exists(Path.Combine(embedded, "yt-dlp.exe")) ||
                File.Exists(Path.Combine(embedded, "ffmpeg.exe")))
                return embedded;
        }
        catch
        {
            // Không có resource nhúng -> bỏ qua.
        }

        // 2. Thư mục tools bên ngoài.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        for (var i = 0; i < 6 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "tools");
            if (Directory.Exists(candidate) &&
                (File.Exists(Path.Combine(candidate, "yt-dlp.exe")) ||
                 File.Exists(Path.Combine(candidate, "ffmpeg.exe"))))
                return candidate;

            dir = dir.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "tools");
    }

    private static string? FindTool(string name)
    {
        if (ToolsDirectory is null)
            return null;

        var path = Path.Combine(ToolsDirectory, name);
        return File.Exists(path) ? path : null;
    }
}
