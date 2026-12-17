using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace MangaDownloader.Services;

/// <summary>Chuẩn hóa tên truyện lấy từ website.</summary>
public static class MangaTitle
{
    /// <summary>
    /// Giải mã HTML và bỏ tiền tố "Truyện" trước tên,
    /// ví dụ "Truyện One Piece" -> "One Piece".
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";

        var value = System.Net.WebUtility.HtmlDecode(HtmlEntity.DeEntitize(text)).Trim();

        value = Regex.Replace(
            value,
            @"^truyện\s+",
            "",
            RegexOptions.IgnoreCase);

        return value.Trim();
    }
}
