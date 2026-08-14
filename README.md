# TruyenQQKO Downloader

C# / .NET 9 / WPF application for downloading manga chapters from TruyenQQKO pages.

## Features
- Analyze a manga URL or a chapter URL.
- Discover chapter links from the series page.
- Read manga pages from `.page-chapter img`.
- Supports `data-original`, `data-src`, `data-lazy-src`, `data-cdn`, then `src`.
- Download images in page order.
- Retry failed images up to 3 times.
- Resume existing files.
- Select chapter range.
- Optional CBZ creation.
- Progress and log display.

## Build
Open a terminal in this folder:

```powershell
dotnet restore
dotnet build -c Release
dotnet run
```

Or open `MangaDownloader.csproj` in Visual Studio 2022 with the .NET 9 SDK installed.

## Important
Use this only for content you are authorized to download and for personal/offline use where permitted by the site's terms and copyright rules.

The site may change its HTML or use anti-bot protection. If a future version stops working, update the selectors in `Services/TruyenQQService.cs`.
