using System.Threading;
using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Win32;
using MangaDownloader.Models;
using MangaDownloader.Services;

namespace MangaDownloader.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly DownloadManager _downloadManager;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _cts;

    private string _url = "";
    private string _title = "";
    private string _folder;
    private decimal? _fromChapter;
    private decimal? _toChapter;
    private SaveMode _saveMode = SaveMode.Both;
    private bool _busy;
    private double _overallProgress;
    private string _overallText = "Chưa bắt đầu";

    public MainViewModel(AppSettings settings)
    {
        _settings = settings;
        _folder = string.IsNullOrWhiteSpace(settings.MangaFolder)
            ? AppPaths.DefaultDownloadFolder("Manga")
            : settings.MangaFolder;

        FolderSuggestions = new ObservableCollection<string>(AppPaths.SuggestedDownloadFolders("Manga"));
        BrowseFolderCommand = new Command(BrowseFolder);

        _downloadManager = new DownloadManager(new TruyenQQService());
        AnalyzeCommand = new AsyncCommand(AnalyzeAsync, () => !Busy);
        DownloadCommand = new AsyncCommand(DownloadAsync, () => !Busy && Chapters.Count > 0);
        CancelCommand = new Command(Cancel, () => Busy);
    }

    public ObservableCollection<string> FolderSuggestions { get; }
    public ICommand BrowseFolderCommand { get; }

    /// <summary>Thư mục thực tế dùng để tải: ô trống thì dùng mặc định.</summary>
    public string EffectiveFolder =>
        string.IsNullOrWhiteSpace(Folder) ? AppPaths.DefaultDownloadFolder("Manga") : Folder.Trim();

    private void BrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Chọn thư mục lưu manga",
            InitialDirectory = Directory.Exists(EffectiveFolder) ? EffectiveFolder : null,
            Multiselect = false
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
            Folder = dialog.FolderName;
    }

    /// <summary>Chọn nguồn phù hợp dựa trên host của URL.</summary>
    private static MangaSourceInfo ResolveSource(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            throw new ArgumentException("URL không hợp lệ.");

        var source = MangaSourceRegistry.Sources.FirstOrDefault(x =>
            uri.Host.Contains(x.HostKeyword, StringComparison.OrdinalIgnoreCase));

        if (source is null)
        {
            var supported = string.Join(", ", MangaSourceRegistry.Sources.Select(x => x.Name));
            throw new ArgumentException(
                $"Chưa hỗ trợ website \"{uri.Host}\". Hiện hỗ trợ: {supported}.");
        }

        return source;
    }

    public ObservableCollection<Chapter> Chapters { get; } = new();

    public string Url { get => _url; set { _url = value; OnPropertyChanged(); } }
    public string Title { get => _title; set { _title = value; OnPropertyChanged(); } }

    public string Folder
    {
        get => _folder;
        set
        {
            _folder = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveFolder));
            _settings.MangaFolder = value;
            SettingsService.Save(_settings);
        }
    }
    public decimal? FromChapter { get => _fromChapter; set { _fromChapter = value; OnPropertyChanged(); } }
    public decimal? ToChapter { get => _toChapter; set { _toChapter = value; OnPropertyChanged(); } }

    /// <summary>Chỉ tải ảnh (không tạo CBZ).</summary>
    public bool SaveImagesOnly
    {
        get => _saveMode == SaveMode.ImagesOnly;
        set
        {
            if (value)
                SaveMode = SaveMode.ImagesOnly;
        }
    }

    /// <summary>Chỉ giữ file CBZ (xóa thư mục ảnh sau khi nén).</summary>
    public bool SaveCbzOnly
    {
        get => _saveMode == SaveMode.CbzOnly;
        set
        {
            if (value)
                SaveMode = SaveMode.CbzOnly;
        }
    }

    /// <summary>Tải cả ảnh và CBZ.</summary>
    public bool SaveBoth
    {
        get => _saveMode == SaveMode.Both;
        set
        {
            if (value)
                SaveMode = SaveMode.Both;
        }
    }

    public SaveMode SaveMode
    {
        get => _saveMode;
        set
        {
            if (_saveMode == value)
                return;

            _saveMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SaveImagesOnly));
            OnPropertyChanged(nameof(SaveCbzOnly));
            OnPropertyChanged(nameof(SaveBoth));
        }
    }
    public bool Busy { get => _busy; private set { _busy = value; OnPropertyChanged(); RaiseCanExecute(); } }

    /// <summary>Bật/tắt nền tối. Lựa chọn được lưu vào settings.json.</summary>
    public bool IsDarkTheme
    {
        get => string.Equals(_settings.Theme, ThemeService.Dark, StringComparison.OrdinalIgnoreCase);
        set
        {
            var theme = value ? ThemeService.Dark : ThemeService.Light;
            if (string.Equals(_settings.Theme, theme, StringComparison.OrdinalIgnoreCase))
                return;

            _settings.Theme = theme;
            SettingsService.Save(_settings);
            ThemeService.Apply(theme);
            OnPropertyChanged();
        }
    }
    public double OverallProgress { get => _overallProgress; private set { _overallProgress = value; OnPropertyChanged(); } }
    public string OverallText { get => _overallText; private set { _overallText = value; OnPropertyChanged(); } }

    public string LogText { get; private set; } = "";

    public ICommand AnalyzeCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand CancelCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? LogAdded;

    private async Task AnalyzeAsync()
    {
        if (string.IsNullOrWhiteSpace(Url))
        {
            AddLog("[ERROR] Hãy nhập URL.");
            return;
        }

        Busy = true;
        _cts = new CancellationTokenSource();

        try
        {
            // Tự nhận diện website từ URL - không cần người dùng chọn.
            var source = ResolveSource(Url);
            _downloadManager.SetSource(source.Source);

            Chapters.Clear();
            Title = "";
            OverallProgress = 0;
            OverallText = "Đang phân tích...";

            var manga = await source.Source.AnalyzeAsync(Url, _cts.Token);
            Title = manga.Title;

            foreach (var chapter in manga.Chapters)
                Chapters.Add(chapter);

            if (Chapters.Count > 0)
            {
                FromChapter = Chapters.Min(x => x.Number == decimal.MaxValue ? 1 : x.Number);
                ToChapter = Chapters.Max(x => x.Number == decimal.MaxValue ? 1 : x.Number);
            }

            AddLog($"[OK] {Title} — tìm thấy {Chapters.Count} chapter.");
        }
        catch (OperationCanceledException)
        {
            AddLog("[INFO] Đã hủy phân tích.");
        }
        catch (Exception ex)
        {
            AddLog("[ERROR] " + ex.Message);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            Busy = false;
        }
    }

    private async Task DownloadAsync()
    {
        Busy = true;
        _cts = new CancellationTokenSource();

        try
        {
            var manga = new Manga
            {
                Title = Title,
                SeriesUrl = Url,
                Chapters = Chapters.ToList()
            };

            if (Chapters == null || Chapters.Count == 0)
            {
                AddLog("Chưa có chapter nào để tải.");
                return;
            }

            // Tự động xác định chapter đầu/cuối nếu người dùng để trống
            var firstChapter = Chapters.Min(x => x.Number);
            var lastChapter = Chapters.Max(x => x.Number);

            var fromChapter = FromChapter ?? firstChapter;
            var toChapter = ToChapter ?? lastChapter;

            // Tự điền lại vào giao diện
            if (FromChapter == null)
                FromChapter = firstChapter;

            if (ToChapter == null)
                ToChapter = lastChapter;

            // Kiểm tra khoảng chapter
            if (fromChapter > toChapter)
            {
                AddLog("Chapter bắt đầu không được lớn hơn chapter kết thúc.");
                return;
            }

            // Đếm số chapter sẽ tải
            var selectedCount = Chapters.Count(x =>
                x.Number >= fromChapter &&
                x.Number <= toChapter);

            var completed = 0;
            OverallProgress = 0;

            await _downloadManager.DownloadAsync(
                manga,
                EffectiveFolder,
                fromChapter,
                toChapter,
                SaveMode,
                (chapter, downloaded, total) =>
                {
                    var current = total == 0 ? 0 : downloaded * 100.0 / total;
                    OverallText = $"Chapter {chapter.Number:0.##} — {downloaded}/{total} ảnh";
                    OverallProgress = selectedCount == 0
                        ? 0
                        : ((completed + current / 100.0) / selectedCount) * 100.0;

                    if (downloaded == total)
                        completed++;
                },
                AddLog,
                _cts.Token);

            OverallText = "Hoàn tất";
            OverallProgress = 100;
        }
        catch (OperationCanceledException)
        {
            OverallText = "Đã hủy";
            AddLog("[INFO] Đã hủy tải.");
        }
        catch (Exception ex)
        {
            OverallText = "Có lỗi";
            AddLog("[ERROR] " + ex.Message);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            Busy = false;
        }
    }

    private void Cancel() => _cts?.Cancel();

    private void AddLog(string message)
    {
        LogText += $"[{DateTime.Now:HH:mm:ss}] {message}\n";
        LogAdded?.Invoke(message);
        OnPropertyChanged(nameof(LogText));
    }

    private void RaiseCanExecute()
    {
        (AnalyzeCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (DownloadCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (CancelCommand as Command)?.RaiseCanExecuteChanged();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
