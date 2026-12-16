using System.IO;
using System.IO.Compression;
using System.Windows.Media.Imaging;

namespace MangaDownloader.Services;

/// <summary>
/// Đọc file truyện CBZ (ZIP chứa ảnh). Mở file 1 lần, nạp từng trang khi cần
/// để không tốn RAM với file nhiều trang.
/// </summary>
public sealed class CbzService : IDisposable
{
    private static readonly string[] ImageExtensions =
        { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".avif" };

    private ZipArchive? _archive;
    private List<ZipArchiveEntry> _entries = new();

    public string FilePath { get; private set; } = "";
    public string FileName => Path.GetFileName(FilePath);
    public int PageCount => _entries.Count;

    public IReadOnlyList<string> PageNames =>
        _entries.Select(e => e.FullName).ToList();

    public void Open(string path)
    {
        Close();

        _archive = ZipFile.OpenRead(path);
        _entries = _archive.Entries
            .Where(e => e.Length > 0)
            .Where(e => ImageExtensions.Contains(Path.GetExtension(e.FullName).ToLowerInvariant()))
            .OrderBy(e => e.FullName, NaturalStringComparer.Instance)
            .ToList();

        FilePath = path;
    }

    /// <summary>Nạp một trang. Trả về null nếu ảnh không đọc/giải mã được.</summary>
    public BitmapSource? LoadPage(int index)
    {
        if (_archive is null || index < 0 || index >= _entries.Count)
            return null;

        try
        {
            using var entryStream = _entries[index].Open();
            using var memory = new MemoryStream();
            entryStream.CopyTo(memory);
            memory.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = memory;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            // Ảnh hỏng hoặc định dạng WPF không hỗ trợ (vd .avif, .webp thiếu codec).
            return null;
        }
    }

    public void Close()
    {
        _archive?.Dispose();
        _archive = null;
        _entries = new();
        FilePath = "";
    }

    public void Dispose() => Close();
}
