using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MangaDownloader.Models;

namespace MangaDownloader.Services;

/// <summary>
/// Nguồn truyện Hentaivnreal (https://hentaivnreal.com).
/// Trang truyện: /truyen/&lt;slug&gt; — danh sách chapter nằm trong table.listing h2.chuong_t.
/// Trang chapter: /truyen/&lt;slug&gt;/&lt;chapter&gt; — ảnh trang nằm trong div#image img (data-idx = thứ tự).
/// </summary>
public sealed class HentaivnRealService : HttpMangaSource
{
    private static readonly Regex SeriesPathRegex =
        new(@"^(?<root>https?://[^/]+/truyen/[^/]+)", RegexOptions.IgnoreCase);

    private static readonly Regex ChapterNumberFromUrlRegex =
        new(@"chap-(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);

    private static readonly Regex NumberInTextRegex =
        new(@"(\d+(?:\.\d+)?)");

    public override string Name => "Hentaivnreal";

    public override async Task<Manga> AnalyzeAsync(string inputUrl, CancellationToken ct = default)
    {
        var trimmed = inputUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var input))
            throw new ArgumentException("URL không hợp lệ.");

        if (!input.Host.Contains("hentaivnreal", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("URL không thuộc Hentaivnreal.");

        var seriesUrl = GetSeriesUrl(input);
        var html = await GetHtmlAsync(seriesUrl, seriesUrl, ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var title = MangaTitle.Clean(FindTitle(doc));
        if (title.Length == 0)
            title = "Truyện không có tên";
        var chapters = ExtractChapters(doc, seriesUrl);

        // Nếu trang truyện không có danh sách chapter, thử tải chính URL được nhập.
        if (chapters.Count == 0 && !string.Equals(seriesUrl, trimmed.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            var chapterDoc = new HtmlDocument();
            chapterDoc.LoadHtml(await GetHtmlAsync(trimmed, seriesUrl, ct));
            chapters = ExtractChapters(chapterDoc, seriesUrl);
        }

        if (chapters.Count == 0)
            throw new InvalidOperationException("Không tìm thấy chapter nào trên trang truyện.");

        return new Manga
        {
            Title = title,
            SeriesUrl = seriesUrl,
            Chapters = chapters
        };
    }

    public override async Task<List<string>> GetImageUrlsAsync(Chapter chapter, CancellationToken ct = default)
    {
        var html = await GetHtmlAsync(chapter.Url, chapter.Url, ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        // Ưu tiên đúng khung đọc ảnh để tránh lẫn logo/banner.
        var container = doc.DocumentNode.SelectSingleNode("//div[@id='image']");
        var nodes = container?.SelectNodes(".//img");

        var isFallback = false;
        if (nodes is null)
        {
            nodes = doc.DocumentNode.SelectNodes("//img");
            isFallback = true;
        }

        if (nodes is null)
            return new List<string>();

        var result = new List<(int Idx, string Url)>();

        for (var order = 0; order < nodes.Count; order++)
        {
            var img = nodes[order];
            var url = FirstNonEmpty(
                img.GetAttributeValue("data-original", ""),
                img.GetAttributeValue("data-src", ""),
                img.GetAttributeValue("data-lazy-src", ""),
                img.GetAttributeValue("src", ""));

            if (string.IsNullOrWhiteSpace(url))
                continue;

            if (isFallback && !url.Contains("/manga-images/", StringComparison.OrdinalIgnoreCase))
                continue;

            // data-idx chính là thứ tự trang do site đánh sẵn.
            var idx = int.TryParse(img.GetAttributeValue("data-idx", ""), out var parsed) ? parsed : order;
            result.Add((idx, NormalizeUrl(WebUtility.HtmlDecode(url), chapter.Url)));
        }

        return result
            .Where(x => !string.IsNullOrWhiteSpace(x.Url))
            .OrderBy(x => x.Idx)
            .Select(x => x.Url)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string GetSeriesUrl(Uri input)
    {
        var match = SeriesPathRegex.Match(input.AbsoluteUri);
        if (!match.Success)
            throw new ArgumentException("URL phải có dạng https://hentaivnreal.com/truyen/<tên-truyện>.");

        return match.Groups["root"].Value.TrimEnd('/');
    }

    private static List<Chapter> ExtractChapters(HtmlDocument doc, string baseUrl)
    {
        var nodes = doc.DocumentNode.SelectNodes(
            "//h2[contains(concat(' ', normalize-space(@class), ' '), ' chuong_t ')]");

        if (nodes is null)
            return new List<Chapter>();

        var entries = new List<(string Title, string Url, decimal? Number)>();

        foreach (var h2 in nodes)
        {
            var anchor = h2.SelectSingleNode("ancestor::a[1]");
            var href = anchor?.GetAttributeValue("href", "").Trim();
            if (string.IsNullOrWhiteSpace(href))
                continue;

            var url = NormalizeUrl(href, baseUrl).TrimEnd('/');
            var title = WebUtility.HtmlDecode(HtmlEntity.DeEntitize(
                h2.GetAttributeValue("title", ""))).Trim();

            if (string.IsNullOrWhiteSpace(title))
                title = WebUtility.HtmlDecode(HtmlEntity.DeEntitize(h2.InnerText)).Trim();

            entries.Add((title, url, ParseChapterNumber(title, url)));
        }

        // Danh sách trên trang thường xếp mới -> cũ. Đi từ cũ -> mới để
        // chapter không có số (vd "Oneshot") được đánh số nối tiếp.
        var result = new List<Chapter>();
        decimal last = 0;

        foreach (var entry in Enumerable.Reverse(entries))
        {
            var number = entry.Number is { } n && n > last ? n : last + 1;
            last = number;

            result.Add(new Chapter
            {
                Number = number,
                Title = string.IsNullOrWhiteSpace(entry.Title) ? $"Chapter {number:0.##}" : MangaTitle.Clean(entry.Title),
                Url = entry.Url
            });
        }

        return result
            .GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .OrderBy(x => x.Number)
            .ToList();
    }

    private static decimal? ParseChapterNumber(string title, string url)
    {
        var m = NumberInTextRegex.Match(title);
        if (m.Success && decimal.TryParse(m.Groups[1].Value,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var fromTitle))
            return fromTitle;

        m = ChapterNumberFromUrlRegex.Match(url);
        if (m.Success && decimal.TryParse(m.Groups[1].Value,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var fromUrl))
            return fromUrl;

        return null;
    }

    private static string? FindTitle(HtmlDocument doc)
    {
        var selectors = new[]
        {
            "//h1[@itemprop='name']",
            "//h1",
            "//meta[@property='og:title']/@content",
            "//title"
        };

        foreach (var selector in selectors)
        {
            var node = doc.DocumentNode.SelectSingleNode(selector);
            var text = node?.GetAttributeValue("content", "") ?? node?.InnerText;
            if (string.IsNullOrWhiteSpace(text))
                continue;

            text = WebUtility.HtmlDecode(HtmlEntity.DeEntitize(text)).Trim();

            // Bỏ hậu tố dạng "Tên truyện | Hentaivn - HentaivnReal" nếu có.
            var pipe = text.IndexOf('|');
            if (pipe >= 0)
                text = text[..pipe].Trim();

            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }

        return null;
    }
}
