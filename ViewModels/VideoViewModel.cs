using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using MangaDownloader.Services;

namespace MangaDownloader.ViewModels;

public sealed class VideoViewModel : INotifyPropertyChanged
{
    private readonly VideoService _service = new();
    private readonly AppSettings _settings;
    private CancellationTokenSource? _cts;

    private string _url = "";
    private string _title = "";
    private string _folder;
    private VideoFormat? _selectedFormat;
    private bool _busy;
    private double _progress;
    private string _progressText = "Chưa bắt đầu";
    private string _toolVersion = "yt-dlp: đang kiểm tra...";
    private bool _autoUpdate;

    public VideoViewModel(AppSettings settings)
    {
        _settings = settings;
        _folder = string.IsNullOrWhiteSpace(settings.VideoFolder)
            ? AppPaths.DefaultDownloadFolder("Vid")
            : settings.VideoFolder;
        _autoUpdate = settings.AutoUpdateYtDlp;

        FolderSuggestions = new ObservableCollection<string>(AppPaths.SuggestedDownloadFolders("Vid"));
        DefaultFolderCommand = new Command(BrowseFolder);

        AnalyzeCommand = new AsyncCommand(AnalyzeAsync, () => !Busy && _service.IsAvailable);
        DownloadCommand = new AsyncCommand(DownloadAsync, () => !Busy && SelectedFormat is not null);
        CancelCommand = new Command(Cancel, () => Busy);
        UpdateToolCommand = new AsyncCommand(UpdateToolAsync, () => !Busy && _service.IsAvailable);
    }

    public ObservableCollection<VideoFormat> Formats { get; } = new();
    public ObservableCollection<string> FolderSuggestions { get; }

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
            _settings.VideoFolder = value;
            SettingsService.Save(_settings);
        }
    }

    /// <summary>Thư mục thực tế dùng để tải: ô trống thì dùng mặc định.</summary>
    public string EffectiveFolder =>
        string.IsNullOrWhiteSpace(Folder) ? AppPaths.DefaultDownloadFolder("Vid") : Folder.Trim();

    private void BrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Chọn thư mục lưu video",
            InitialDirectory = Directory.Exists(EffectiveFolder) ? EffectiveFolder : null,
            Multiselect = false
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
            Folder = dialog.FolderName;
    }

    public VideoFormat? SelectedFormat
    {
        get => _selectedFormat;
        set { _selectedFormat = value; OnPropertyChanged(); RaiseCanExecute(); }
    }

    public bool Busy
    {
        get => _busy;
        private set { _busy = value; OnPropertyChanged(); RaiseCanExecute(); }
    }

    public double Progress { get => _progress; private set { _progress = value; OnPropertyChanged(); } }
    public string ProgressText { get => _progressText; private set { _progressText = value; OnPropertyChanged(); } }
    public string ToolVersion { get => _toolVersion; private set { _toolVersion = value; OnPropertyChanged(); } }

    public bool AutoUpdate
    {
        get => _autoUpdate;
        set
        {
            _autoUpdate = value;
            OnPropertyChanged();
            _settings.AutoUpdateYtDlp = value;
            SettingsService.Save(_settings);
        }
    }

    public System.Windows.Input.ICommand AnalyzeCommand { get; }
    public System.Windows.Input.ICommand DownloadCommand { get; }
    public System.Windows.Input.ICommand CancelCommand { get; }
    public System.Windows.Input.ICommand UpdateToolCommand { get; }
    public System.Windows.Input.ICommand DefaultFolderCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? LogAdded;

    /// <summary>Gọi lúc khởi động: kiểm tra phiên bản và tự cập nhật yt-dlp nếu được bật.</summary>
    public async Task InitializeAsync()
    {
        if (!_service.IsAvailable)
        {
            ToolVersion = "yt-dlp: KHÔNG TÌM THẤY (đặt vào thư mục tools)";
            AddLog("[WARN] Không tìm thấy tools\\yt-dlp.exe.");
            return;
        }

        try
        {
            ToolVersion = "yt-dlp: " + await _service.GetVersionAsync();

            if (AutoUpdate)
            {
                AddLog("[INFO] Đang kiểm tra cập nhật yt-dlp...");
                var result = await _service.UpdateYtDlpAsync(AddLog);
                ToolVersion = "yt-dlp: " + result.AfterVersion;
                AddLog("[INFO] " + result.Message);
            }
        }
        catch (Exception ex)
        {
            AddLog("[ERROR] Kiểm tra yt-dlp: " + ex.Message);
        }
    }

    private async Task UpdateToolAsync()
    {
        Busy = true;
        try
        {
            var result = await _service.UpdateYtDlpAsync(AddLog);
            ToolVersion = "yt-dlp: " + result.AfterVersion;
            AddLog("[INFO] " + result.Message);
        }
        catch (Exception ex)
        {
            AddLog("[ERROR] " + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task AnalyzeAsync()
    {
        if (string.IsNullOrWhiteSpace(Url))
        {
            AddLog("[ERROR] Hãy nhập URL video.");
            return;
        }

        Busy = true;
        _cts = new CancellationTokenSource();

        try
        {
            Formats.Clear();
            SelectedFormat = null;
            Title = "";
            Progress = 0;
            ProgressText = "Đang phân tích...";

            var info = await _service.GetInfoAsync(Url, AddLog, _cts.Token);
            Title = info.Title;

            foreach (var f in info.Formats)
                Formats.Add(f);

            SelectedFormat = Formats.FirstOrDefault(f => f.HasVideo) ?? Formats.FirstOrDefault();

            var duration = info.Duration is { } d ? TimeSpan.FromSeconds(d).ToString(@"hh\:mm\:ss") : "?";
            AddLog($"[OK] {info.Title} — {info.Formats.Count} format, thời lượng {duration}");
            ProgressText = "Đã phân tích";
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
        if (SelectedFormat is null)
            return;

        Busy = true;
        _cts = new CancellationTokenSource();
        Progress = 0;
        ProgressText = "Đang tải...";

        try
        {
            await _service.DownloadAsync(
                Url,
                SelectedFormat,
                EffectiveFolder,
                p => { Progress = p; ProgressText = $"Đang tải... {p}%"; },
                AddLog,
                _cts.Token);

            ProgressText = "Hoàn tất";
            AddLog("[OK] Đã tải video xong.");
        }
        catch (OperationCanceledException)
        {
            ProgressText = "Đã hủy";
            AddLog("[INFO] Đã hủy tải video.");
        }
        catch (Exception ex)
        {
            ProgressText = "Có lỗi";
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

    private void AddLog(string message) => LogAdded?.Invoke(message);

    private void RaiseCanExecute()
    {
        (AnalyzeCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (DownloadCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (CancelCommand as Command)?.RaiseCanExecuteChanged();
        (UpdateToolCommand as AsyncCommand)?.RaiseCanExecuteChanged();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
