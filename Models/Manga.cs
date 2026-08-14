namespace MangaDownloader.Models;

public sealed class Manga
{
    public string Title { get; init; } = "";
    public string SeriesUrl { get; init; } = "";
    public List<Chapter> Chapters { get; init; } = new();
}
