using System.Collections.ObjectModel;

namespace MangaDownloader.Services;

/// <summary>
/// Danh sách các nguồn truyện đang được hỗ trợ.
/// Thêm website mới = tạo 1 class implement IMangaSource rồi đăng ký ở đây.
/// </summary>
public static class MangaSourceRegistry
{
    public static IReadOnlyList<MangaSourceInfo> Sources { get; } = new ReadOnlyCollection<MangaSourceInfo>(
        new List<MangaSourceInfo>
        {
            new("truyenqq", "TruyenQQKO", "truyenqq", new TruyenQQService()),
            new("hentaivnreal", "Hentaivnreal", "hentaivnreal", new HentaivnRealService()),
        });
}
