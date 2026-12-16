using MangaDownloader.Models;

namespace MangaDownloader.Services;

/// <summary>
/// Giao diện chung cho mọi nguồn truyện (website) mà ứng dụng hỗ trợ.
/// Mỗi website chỉ cần implement 3 thao tác: phân tích URL, lấy danh sách ảnh, tải ảnh.
/// </summary>
public interface IMangaSource
{
    /// <summary>Tên hiển thị của nguồn, ví dụ "TruyenQQKO".</summary>
    string Name { get; }

    /// <summary>
    /// Nhận URL truyện hoặc URL chapter, trả về thông tin truyện kèm danh sách chapter.
    /// </summary>
    Task<Manga> AnalyzeAsync(string inputUrl, CancellationToken ct = default);

    /// <summary>Lấy danh sách URL ảnh của một chapter, theo đúng thứ tự trang.</summary>
    Task<List<string>> GetImageUrlsAsync(Chapter chapter, CancellationToken ct = default);

    /// <summary>Tải một ảnh về đường dẫn đích. Bỏ qua nếu file đã tồn tại và có dữ liệu.</summary>
    Task DownloadImageAsync(string imageUrl, string outputPath, string referer, CancellationToken ct = default);
}

/// <summary>Thông tin một nguồn để hiển thị trên giao diện.</summary>
public sealed record MangaSourceInfo(string Id, string Name, string HostKeyword, IMangaSource Source);
