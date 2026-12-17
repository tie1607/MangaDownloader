using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MangaDownloader.Services;

/// <summary>
/// Lấy ảnh bìa cho media đã tải về máy.
/// Ưu tiên file ảnh đi kèm (yt-dlp ghi ra khi tải), sau đó trích từ chính file
/// (khung hình đầu của video hoặc ảnh bìa nhúng trong file âm thanh) và lưu đệm.
/// </summary>
public static class ThumbnailProvider
{
    private static readonly string CacheDirectory =
        Path.Combine(AppPaths.DataDirectory, "thumbnails");

    /// <summary>Trả về đường dẫn ảnh bìa (hoặc null nếu không lấy được).</summary>
    public static async Task<string?> GetAsync(MediaItem item)
    {
        // 1. Ảnh đi kèm file media.
        var sidecar = item.ThumbnailPath;
        if (sidecar.Length > 0)
            return sidecar;

        // 2. Ảnh đã trích trước đó.
        var cache = CachePath(item);
        if (File.Exists(cache))
            return cache;

        if (ToolLocator.FfmpegPath is null)
            return null;

        try
        {
            Directory.CreateDirectory(CacheDirectory);
        }
        catch
        {
            return null;
        }

        var ok = item.IsAudio
            ? await ExtractEmbeddedCoverAsync(item.Path, cache)
            : await ExtractVideoFrameAsync(item.Path, cache);

        return ok && File.Exists(cache) ? cache : null;
    }

    /// <summary>Mỗi file media có một ảnh đệm riêng theo đường dẫn + thời gian sửa.</summary>
    private static string CachePath(MediaItem item)
    {
        var key = $"{item.Path.ToLowerInvariant()}|{item.Modified.Ticks}|{item.Size}";
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(CacheDirectory, hash[..16].ToLowerInvariant() + ".jpg");
    }

    /// <summary>Trích một khung hình ở giây thứ 5 (hoặc đầu video nếu video quá ngắn).</summary>
    private static async Task<bool> ExtractVideoFrameAsync(string input, string output)
    {
        if (await RunFfmpegAsync(input, output, "00:00:05"))
            return true;

        return await RunFfmpegAsync(input, output, "00:00:00");
    }

    /// <summary>Trích ảnh bìa nhúng trong file âm thanh (nếu có).</summary>
    private static async Task<bool> ExtractEmbeddedCoverAsync(string input, string output)
    {
        var args = new[]
        {
            "-v", "error",
            "-i", input,
            "-an", "-frames:v", "1",
            "-vf", "scale=640:-2",
            "-q:v", "3",
            "-y", output
        };

        return await RunAsync(args);
    }

    private static async Task<bool> RunFfmpegAsync(string input, string output, string seek)
    {
        var args = new[]
        {
            "-v", "error",
            "-ss", seek,
            "-i", input,
            "-frames:v", "1",
            "-vf", "scale=640:-2",
            "-q:v", "3",
            "-y", output
        };

        return await RunAsync(args);
    }

    private static async Task<bool> RunAsync(string[] args)
    {
        var exe = ToolLocator.FfmpegPath;
        if (exe is null)
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi);
            if (process is null)
                return false;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return false;
            }

            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
