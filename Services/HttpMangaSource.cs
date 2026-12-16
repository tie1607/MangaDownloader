using System.IO;
using System.Net;
using System.Net.Http;
using MangaDownloader.Models;

namespace MangaDownloader.Services;

/// <summary>
/// Base class dùng chung cho các nguồn truyện tải qua HTTP/HTML.
/// Cung cấp HttpClient cấu hình sẵn, hàm lấy HTML và tải ảnh.
/// </summary>
public abstract class HttpMangaSource : IMangaSource
{
    protected readonly HttpClient Http;

    protected HttpMangaSource()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            UseCookies = true,
            CookieContainer = new CookieContainer()
        };

        Http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/150.0.0.0 Safari/537.36");
        Http.DefaultRequestHeaders.Accept.ParseAdd(
            "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
        Http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7");
    }

    public abstract string Name { get; }

    public abstract Task<Manga> AnalyzeAsync(string inputUrl, CancellationToken ct = default);

    public abstract Task<List<string>> GetImageUrlsAsync(Chapter chapter, CancellationToken ct = default);

    protected async Task<string> GetHtmlAsync(string url, string referer, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Referrer = new Uri(referer);

        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    public virtual async Task DownloadImageAsync(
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

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(
            outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, true);

        await input.CopyToAsync(output, ct);
    }

    protected static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";

    /// <summary>Chuẩn hóa URL ảnh: bỏ scheme tương đối, thêm base nếu là đường dẫn tương đối.</summary>
    protected static string NormalizeUrl(string url, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(url))
            return "";

        url = url.Trim();

        if (url.StartsWith("//"))
            return "https:" + url;

        if (url.StartsWith("/"))
            return new Uri(new Uri(baseUrl), url).AbsoluteUri;

        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute))
            return absolute.AbsoluteUri;

        return Uri.TryCreate(new Uri(baseUrl), url, out var combined) ? combined.AbsoluteUri : "";
    }
}
