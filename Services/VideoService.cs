using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MangaDownloader.Services;

/// <summary>Một mục có thể tải: video (kèm audio tốt nhất) hoặc audio.</summary>
public sealed class VideoFormat
{
    public string FormatId { get; init; } = "";
    public string Ext { get; init; } = "";
    public int Height { get; init; }
    public int Width { get; init; }
    public double? Fps { get; init; }
    public string VCodec { get; init; } = "";
    public string ACodec { get; init; } = "";
    public long? FileSize { get; init; }
    public string Note { get; init; } = "";

    public bool HasVideo => !string.IsNullOrEmpty(VCodec) && VCodec != "none";
    public bool HasAudio => !string.IsNullOrEmpty(ACodec) && ACodec != "none";

    /// <summary>Chỉ là audio thuần (dùng cho danh sách tải âm thanh).</summary>
    public bool IsAudioOnly => !HasVideo && HasAudio;

    /// <summary>
    /// Chất lượng của video: độ phân giải, hoặc chiều cao ước lượng từ
    /// Width/Note khi yt-dlp không trả về Height (một số mục "story", ảnh...).
    /// </summary>
    public int Resolution => Height > 0
        ? Height
        : NoteQuality > 0
            ? NoteQuality
            : Width > 0 ? (int)Math.Round(Width * 9.0 / 16.0) : 0;

    /// <summary>Số "p" đọc được từ format_note, ví dụ "720p60" -> 720.</summary>
    private int NoteQuality
    {
        get
        {
            var m = System.Text.RegularExpressions.Regex.Match(Note, @"(\d{3,4})p");
            return m.Success && int.TryParse(m.Groups[1].Value, out var value) ? value : 0;
        }
    }

    /// <summary>Nhãn chất lượng ngắn, ví dụ "720p".</summary>
    public string QualityText => Resolution > 0 ? $"{Resolution}p" : "video";

    /// <summary>Chất lượng kèm fps khi cao hơn 30, ví dụ "720p60".</summary>
    public string QualityWithFps =>
        Fps is { } fps && fps > 31 ? $"{QualityText}{fps:0}" : QualityText;

    public string DisplayName
    {
        get
        {
            var parts = new List<string>();

            if (HasVideo)
                parts.Add(QualityText);
            else
                parts.Add("audio");

            parts.Add(Ext.ToUpperInvariant());

            if (!string.IsNullOrWhiteSpace(Note))
                parts.Add(Note);

            if (FileSize is { } size)
                parts.Add(FormatSize(size));

            return string.Join(" · ", parts);
        }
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

public sealed class VideoInfo
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Uploader { get; init; } = "";
    public double? Duration { get; init; }
    public List<VideoFormat> Formats { get; init; } = new();
}

/// <summary>Kết quả kiểm tra/cập nhật yt-dlp.</summary>
public sealed record YtDlpUpdateResult(string BeforeVersion, string AfterVersion, bool Updated, string Message);

/// <summary>
/// Tải video từ YouTube/Facebook/X... thông qua yt-dlp (kèm ffmpeg).
/// </summary>
public sealed class VideoService
{
    private static readonly Regex PercentRegex = new(@"\[download\]\s+(\d+(?:\.\d+)?)%", RegexOptions.Compiled);

    public string? YtDlpPath => ToolLocator.YtDlpPath;
    public string? FfmpegPath => ToolLocator.FfmpegPath;
    public bool IsAvailable => YtDlpPath is not null;

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        var exe = YtDlpPath ?? throw new InvalidOperationException("Không tìm thấy yt-dlp.exe.");
        var output = new StringBuilder();
        await RunAsync(exe, new[] { "--version" }, line => output.AppendLine(line), null, ct);
        return output.ToString().Trim();
    }

    /// <summary>Gọi "yt-dlp -U" để tự cập nhật lên bản mới nhất nếu có.</summary>
    public async Task<YtDlpUpdateResult> UpdateYtDlpAsync(Action<string>? log = null, CancellationToken ct = default)
    {
        var exe = YtDlpPath ?? throw new InvalidOperationException("Không tìm thấy yt-dlp.exe.");
        var before = await GetVersionAsync(ct);
        var lines = new StringBuilder();

        await RunAsync(exe, new[] { "-U" }, line =>
        {
            lines.AppendLine(line);
            log?.Invoke(line);
        }, null, ct);

        var after = await GetVersionAsync(ct);
        var updated = !string.Equals(before, after, StringComparison.Ordinal);

        var message = updated
            ? $"Đã cập nhật yt-dlp: {before} → {after}"
            : $"yt-dlp đang ở bản mới nhất: {after}";

        return new YtDlpUpdateResult(before, after, updated, message);
    }

    public async Task<VideoInfo> GetInfoAsync(string url, Action<string>? log = null, CancellationToken ct = default)
    {
        var exe = YtDlpPath ?? throw new InvalidOperationException("Không tìm thấy yt-dlp.exe.");
        var json = new StringBuilder();
        var errors = new StringBuilder();

        var exit = await RunAsync(
            exe,
            new[] { "-J", "--no-playlist", "--no-warnings", url },
            line => json.AppendLine(line),
            line => { errors.AppendLine(line); log?.Invoke(line); },
            ct);

        if (exit != 0 || json.Length == 0)
            throw new InvalidOperationException(
                "Không lấy được thông tin video. " + FirstError(errors.ToString()));

        using var doc = JsonDocument.Parse(json.ToString());
        var root = doc.RootElement;

        var formats = new List<VideoFormat>();
        if (root.TryGetProperty("formats", out var formatsEl) && formatsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in formatsEl.EnumerateArray())
            {
                var format = new VideoFormat
                {
                    FormatId = Str(f, "format_id"),
                    Ext = Str(f, "ext"),
                    Height = Int(f, "height"),
                    Width = Int(f, "width"),
                    VCodec = Str(f, "vcodec"),
                    ACodec = Str(f, "acodec"),
                    Fps = Double(f, "fps"),
                    FileSize = Long(f, "filesize") ?? Long(f, "filesize_approx"),
                    Note = Str(f, "format_note")
                };

                if (!format.HasVideo && !format.HasAudio)
                    continue;

                if (format.HasVideo && format.Resolution <= 0)
                    continue;

                formats.Add(format);
            }
        }

        // Giữ lựa chọn gọn: mỗi độ phân giải video 1 dòng (ưu tiên bản có sẵn audio,
        // rồi tới dung lượng lớn hơn), cộng các mục audio thuần.
        var videos = formats
            .Where(f => f.HasVideo)
            .GroupBy(f => (f.Resolution, f.Ext))
            .Select(g => g
                .OrderByDescending(f => f.HasAudio)
                .ThenByDescending(f => f.FileSize ?? 0)
                .First())
            .OrderByDescending(f => f.Resolution)
            .ToList();

        var audios = formats
            .Where(f => f.IsAudioOnly)
            .GroupBy(f => f.Ext)
            .Select(g => g.OrderByDescending(f => f.FileSize ?? 0).First())
            .ToList();

        return new VideoInfo
        {
            Id = Str(root, "id"),
            Title = Str(root, "title"),
            Uploader = Str(root, "uploader"),
            Duration = root.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
                ? d.GetDouble() : null,
            Formats = videos.Concat(audios).ToList()
        };
    }

    public async Task DownloadAsync(
        string url,
        VideoFormat format,
        string folder,
        string mediaId,
        Action<int>? progress,
        Action<string>? log,
        CancellationToken ct = default)
    {
        var exe = YtDlpPath ?? throw new InvalidOperationException("Không tìm thấy yt-dlp.exe.");
        Directory.CreateDirectory(folder);

        // Chất lượng của bản tải: dùng để phân biệt các bản của cùng một video
        // (720p, 1080p, audio-m4a...) và để tránh tải lại.
        var quality = format.HasVideo ? format.QualityWithFps : "audio-" + format.Ext;

        if (mediaId.Length > 0)
        {
            var existing = Directory
                .EnumerateFiles(folder, $"* [{mediaId}] [{quality}].*")
                .FirstOrDefault();

            if (existing is not null)
            {
                log?.Invoke(
                    $"[INFO] Đã có bản {quality} của video này, bỏ qua tải lại: {Path.GetFileName(existing)}");
                progress?.Invoke(100);
                return;
            }
        }

        var selector = format.HasVideo && !format.HasAudio
            ? $"{format.FormatId}+bestaudio/{format.FormatId}"
            : format.FormatId;

        var args = new List<string>
        {
            "-f", selector,
            "--no-playlist",
            "--newline",
            // Tải ảnh bìa (bỏ qua nếu nguồn không có) để hiển thị trong app.
            "--write-thumbnail",
            // Đổi sang jpg vì WPF không đọc được webp.
            "--convert-thumbnails", "jpg",
            // Tên file kèm id video + chất lượng để nhiều bản tải cùng tồn tại.
            "-o", Path.Combine(folder, "%(title)s [%(id)s] [" + quality + "].%(ext)s"),
        };

        if (format.HasVideo)
            args.AddRange(new[] { "--merge-output-format", "mp4" });

        if (FfmpegPath is not null)
            args.AddRange(new[] { "--ffmpeg-location", Path.GetDirectoryName(FfmpegPath)! });

        args.Add(url);

        var exit = await RunAsync(exe, args, line =>
        {
            var m = PercentRegex.Match(line);
            if (m.Success && double.TryParse(m.Groups[1].Value,
                    System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var pct))
                progress?.Invoke((int)Math.Clamp(pct, 0, 100));

            if (line.StartsWith("[download]", StringComparison.Ordinal) ||
                line.StartsWith("[Merger]", StringComparison.Ordinal) ||
                line.StartsWith("[ExtractAudio]", StringComparison.Ordinal))
                log?.Invoke(line);
        }, line => log?.Invoke(line), ct);

        if (ct.IsCancellationRequested)
            throw new OperationCanceledException();

        if (exit != 0)
            throw new InvalidOperationException("yt-dlp tải video thất bại (exit code " + exit + ").");

        progress?.Invoke(100);
    }

    /// <summary>Chạy process, đọc stdout/stderr theo từng dòng, hỗ trợ hủy.</summary>
    private static async Task<int> RunAsync(
        string exe,
        IEnumerable<string> args,
        Action<string> onOutput,
        Action<string>? onError,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        process.Start();

        using var reg = ct.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); } catch { /* đã tắt */ }
        });

        var stdoutTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync()) is not null)
                onOutput(line);
        });

        var stderrTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await process.StandardError.ReadLineAsync()) is not null)
                onError?.Invoke(line);
        });

        await Task.WhenAll(stdoutTask, stderrTask);
        await process.WaitForExitAsync(CancellationToken.None);
        return process.ExitCode;
    }

    private static string FirstError(string errors)
    {
        var line = errors
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault(x => x.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
            ?? errors.Trim();

        return line.Length > 300 ? line[..300] : line;
    }

    private static string Str(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static int Int(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
           v.TryGetInt32(out var i) ? i : 0;

    private static double? Double(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
           v.TryGetDouble(out var d) ? d : null;

    private static long? Long(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
           v.TryGetInt64(out var l) ? l : null;
}
