using System.IO;
using System.IO.Compression;
using MangaDownloader.Models;

namespace MangaDownloader.Services;

/// <summary>Kiểu lưu khi tải manga: chỉ ảnh, chỉ CBZ, hay cả hai.</summary>
public enum SaveMode
{
    ImagesOnly,
    CbzOnly,
    Both
}

public sealed class DownloadManager
{
    private IMangaSource _service;

    public DownloadManager(IMangaSource service)
    {
        _service = service;
    }

    public void SetSource(IMangaSource service) => _service = service;

    public async Task DownloadAsync(
        Manga manga,
        string rootFolder,
        decimal fromChapter,
        decimal toChapter,
        SaveMode saveMode,
        Action<Chapter, int, int>? progress,
        Action<string>? log,
        CancellationToken ct)
    {
        var selected = manga.Chapters
            .Where(x => x.Number >= fromChapter && x.Number <= toChapter)
            .OrderBy(x => x.Number)
            .ToList();

        if (selected.Count == 0)
            throw new InvalidOperationException("Không tìm thấy chapter trong khoảng đã chọn.");

        var mangaFolder = Path.Combine(rootFolder, Sanitize(manga.Title));
        Directory.CreateDirectory(mangaFolder);

        foreach (var chapter in selected)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                chapter.Status = "Đang lấy danh sách ảnh...";
                var images = await _service.GetImageUrlsAsync(chapter, ct);

                chapter.Total = images.Count;
                chapter.Downloaded = 0;

                if (images.Count == 0)
                {
                    chapter.Status = "Không tìm thấy ảnh";
                    log?.Invoke($"[WARN] {chapter.Title}: không tìm thấy ảnh.");
                    continue;
                }

                var chapterNumberText = chapter.Number
                    .ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

                var folderName = $"Chapter {chapterNumberText}";
                log?.Invoke($"[DEBUG] Number={chapter.Number}, Title={chapter.Title}, Folder={folderName}");
                var chapterFolder = Path.Combine(mangaFolder, folderName);
                Directory.CreateDirectory(chapterFolder);

                for (var i = 0; i < images.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    var extension = GuessExtension(images[i]);
                    var output = Path.Combine(chapterFolder, $"{i + 1:000}{extension}");

                    var success = false;
                    Exception? last = null;

                    for (var retry = 1; retry <= 3 && !success; retry++)
                    {
                        try
                        {
                            await _service.DownloadImageAsync(images[i], output, chapter.Url, ct);
                            success = true;
                        }
                        catch (Exception ex) when (retry < 3)
                        {
                            last = ex;
                            log?.Invoke($"[RETRY] {chapter.Title} ảnh {i + 1}: lần {retry + 1}/3");
                            await Task.Delay(TimeSpan.FromSeconds(retry), ct);
                        }
                    }

                    if (!success)
                        throw new IOException($"Không tải được ảnh {i + 1}.", last);

                    chapter.Downloaded++;
                    progress?.Invoke(chapter, chapter.Downloaded, chapter.Total);
                }

                if (saveMode != SaveMode.ImagesOnly)
                {
                    chapter.Status = "Đang tạo CBZ...";
                    var cbzFolder = Path.Combine(mangaFolder, "cbz_files");
                    Directory.CreateDirectory(cbzFolder);
                    var cbz = Path.Combine(cbzFolder,$"{folderName}.cbz");
                    if (File.Exists(cbz))
                    {
                        log?.Invoke(
                            $"[INFO] Chương {chapter.Number}: CBZ đã tồn tại, bỏ qua tạo lại.");
                    }
                    else
                    {
                        // Nén trên thread nền để giao diện không bị đóng băng
                        // (nhờ vậy vẫn dùng/tải video ở tab khác cùng lúc được).
                        var level = saveMode == SaveMode.CbzOnly
                            ? CompressionLevel.Optimal
                            : CompressionLevel.NoCompression;

                        await Task.Run(
                            () => ZipFile.CreateFromDirectory(chapterFolder, cbz, level, false),
                            ct);

                        log?.Invoke(
                            $"[OK] Chương {chapter.Number}: Đã tạo CBZ.");

                        // Chỉ giữ CBZ: xóa thư mục ảnh sau khi nén thành công.
                        if (saveMode == SaveMode.CbzOnly)
                        {
                            try
                            {
                                await Task.Run(() => Directory.Delete(chapterFolder, true), ct);
                                log?.Invoke(
                                    $"[INFO] Chương {chapter.Number}: Đã xóa thư mục ảnh (chỉ giữ CBZ).");
                            }
                            catch (Exception ex)
                            {
                                log?.Invoke(
                                    $"[WARN] Chương {chapter.Number}: không xóa được thư mục ảnh: {ex.Message}");
                            }
                        }
                    }
                }

                chapter.Status = "Đã tải";
                log?.Invoke($"[OK] {chapter.Title}: {images.Count} ảnh.");
            }
            catch (OperationCanceledException)
            {
                chapter.Status = "Đã hủy";
                throw;
            }
            catch (Exception ex)
            {
                chapter.Status = "Lỗi";
                log?.Invoke($"[ERROR] {chapter.Title}: {ex.Message}");
            }
        }
    }

    private static string GuessExtension(string url)
    {
        try
        {
            var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
            return ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" ? ext : ".jpg";
        }
        catch
        {
            return ".jpg";
        }
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');

        return string.IsNullOrWhiteSpace(name) ? "Manga" : name.Trim();
    }
}
