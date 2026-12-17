using System.IO;
using System.Net.Http;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MangaDownloader.Models;

namespace MangaDownloader.Services;

public sealed class TruyenQQService : IMangaSource
{
    private readonly HttpClient _http;

    public string Name => "TruyenQQKO";

    public TruyenQQService()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            UseCookies = true,
            CookieContainer = new CookieContainer()
        };

        _http = new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(45);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/150.0.0.0 Safari/537.36 OPR/134.0.0.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd(
            "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7");
    }

    public async Task<Manga> AnalyzeAsync(string inputUrl, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(inputUrl.Trim(), UriKind.Absolute, out var input))
            throw new ArgumentException("URL không hợp lệ.");

        var seriesUrl = GetSeriesUrl(input);
        var html = await GetHtmlAsync(seriesUrl, seriesUrl, ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var title = MangaTitle.Clean(FindTitle(doc));
        if (title.Length == 0)
            title = "Truyện không có tên";
        var chapters = ExtractChapters(doc, seriesUrl);

        // Nếu trang series không chứa chapter list, thử chính trang chapter.
        if (chapters.Count == 0 && !string.Equals(seriesUrl, input.AbsoluteUri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            var chapterHtml = await GetHtmlAsync(input.AbsoluteUri, seriesUrl, ct);
            var chapterDoc = new HtmlDocument();
            chapterDoc.LoadHtml(chapterHtml);
            chapters = ExtractChapters(chapterDoc, seriesUrl);

            // Đảm bảo chapter được nhập vào luôn xuất hiện trong danh sách.
            if (!chapters.Any(x => string.Equals(x.Url, input.AbsoluteUri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)))
            {
                chapters.Add(new Chapter
                {
                    Number = ExtractChapterNumber(input.AbsoluteUri),
                    Title = ExtractChapterTitle(input.AbsoluteUri),
                    Url = input.AbsoluteUri.TrimEnd('/')
                });
            }
        }

        chapters = chapters
            .GroupBy(x => x.Url, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .OrderBy(x => x.Number)
            .ThenBy(x => x.Title)
            .ToList();

        return new Manga
        {
            Title = title,
            SeriesUrl = seriesUrl,
            Chapters = chapters
        };
    }

    public async Task<List<string>> GetImageUrlsAsync(Chapter chapter, CancellationToken ct = default)
    {
        var html = await GetHtmlAsync(chapter.Url, chapter.Url, ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var result = new List<string>();
        var nodes = doc.DocumentNode.SelectNodes("//div[contains(concat(' ', normalize-space(@class), ' '), ' page-chapter ')]//img")
                    ?? doc.DocumentNode.SelectNodes("//img");

        if (nodes is null)
            return result;

        foreach (var img in nodes)
        {
            var url = FirstNonEmpty(
                img.GetAttributeValue("data-original", ""),
                img.GetAttributeValue("data-src", ""),
                img.GetAttributeValue("data-lazy-src", ""),
                img.GetAttributeValue("data-cdn", ""),
                img.GetAttributeValue("src", ""));

            if (string.IsNullOrWhiteSpace(url))
                continue;

            if (url.StartsWith("//"))
                url = "https:" + url;
            else if (url.StartsWith("/"))
                url = new Uri(new Uri(chapter.Url), url).AbsoluteUri;

            if (Uri.TryCreate(url, UriKind.Absolute, out _))
                result.Add(WebUtility.HtmlDecode(url));
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task DownloadImageAsync(
        string imageUrl,
        string outputPath,
        string referer,
        CancellationToken ct = default)
    {
        if (File.Exists(outputPath) && new FileInfo(outputPath).Length > 0)
            return;

        using var request = new HttpRequestMessage(HttpMethod.Get, imageUrl);
        request.Headers.Referrer = new Uri(referer);
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Dest", "image");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Mode", "no-cors");
        request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", "cross-site");

        using var response = await _http.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            ct);

        response.EnsureSuccessStatusCode();

        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(
            outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, true);

        await input.CopyToAsync(output, ct);
    }

    private async Task<string> GetHtmlAsync(string url, string referer, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Referrer = new Uri(referer);

        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    private static string GetSeriesUrl(Uri input)
    {
        var path = input.AbsolutePath.TrimEnd('/');
        path = Regex.Replace(path, @"-chap-[^/]+$", "", RegexOptions.IgnoreCase);

        var builder = new UriBuilder(input)
        {
            Path = path,
            Query = "",
            Fragment = ""
        };
        return builder.Uri.AbsoluteUri.TrimEnd('/');
    }

    private static List<Chapter> ExtractChapters(HtmlDocument doc, string baseUrl)
    {
        var result = new List<Chapter>();
        var anchors = doc.DocumentNode.SelectNodes("//a[@href]");
        if (anchors is null) return result;

        foreach (var a in anchors)
        {
            var href = a.GetAttributeValue("href", "").Trim();
            if (string.IsNullOrWhiteSpace(href)) continue;

            if (href.StartsWith("//")) href = "https:" + href;
            else if (href.StartsWith("/")) href = new Uri(new Uri(baseUrl), href).AbsoluteUri;

            if (!href.Contains("/truyen-tranh/", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!Regex.IsMatch(href, @"-chap-[^/?#]+", RegexOptions.IgnoreCase))
                continue;

            var title = MangaTitle.Clean(
                WebUtility.HtmlDecode(HtmlEntity.DeEntitize(a.InnerText)));

            if (string.IsNullOrWhiteSpace(title))
                title = ExtractChapterTitle(href);

            // Ưu tiên lấy số chapter từ tên hiển thị.
            // Ví dụ: "Chương 154.5" -> 154.5
            var number = ExtractChapterNumberFromTitle(title);

            // Nếu không lấy được từ title thì mới lấy từ URL
            if (number == decimal.MaxValue)
                number = ExtractChapterNumber(href);

            result.Add(new Chapter
            {
                Number = number,
                Title = title,
                Url = href.Split('#')[0].TrimEnd('/')
            });
        }

        return result;
    }

    private static string? FindTitle(HtmlDocument doc)
    {
        var selectors = new[]
        {
            "//h1",
            "//h2",
            "//meta[@property='og:title']/@content",
            "//title"
        };

        foreach (var selector in selectors)
        {
            var node = doc.DocumentNode.SelectSingleNode(selector);
            var text = node?.GetAttributeValue("content", "") ?? node?.InnerText;
            if (!string.IsNullOrWhiteSpace(text))
                return WebUtility.HtmlDecode(HtmlEntity.DeEntitize(text).Trim());
        }

        return null;
    }

    private static decimal ExtractChapterNumberFromTitle(string title)
    {
        var m = Regex.Match(
            title,
            @"(?:chapter|chương)\s*(\d+(?:\.\d+)?)",
            RegexOptions.IgnoreCase);

        if (!m.Success)
            return decimal.MaxValue;

        return decimal.TryParse(
            m.Groups[1].Value,
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var number)
                ? number
                : decimal.MaxValue;
    }

    private static decimal ExtractChapterNumber(string url)
    {
        var m = Regex.Match(
            url,
            @"-chap-(\d+(?:\.\d+)?)",
            RegexOptions.IgnoreCase);

        if (!m.Success)
            return decimal.MaxValue;

        return decimal.TryParse(
            m.Groups[1].Value,
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var number)
                ? number
                : decimal.MaxValue;
    }

    private static string ExtractChapterTitle(string url)
    {
        var m = Regex.Match(url, @"-chap-([^/?#]+)", RegexOptions.IgnoreCase);
        return m.Success ? "Chapter " + m.Groups[1].Value : "Chapter";
    }

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
}
