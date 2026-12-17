using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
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
    private VideoFormat? _selectedVideoFormat;
    private VideoFormat? _selectedAudioFormat;
    private MediaItem? _selectedMedia;
    private MediaItem? _playingMedia;
    private bool _playerVisible;
    private string _mediaId = "";
    private bool _busy;
    private double _progress;
    private string _progressText = "Chưa bắt đầu";
    private string _toolVersion = "yt-dlp: đang kiểm tra...";
    private bool _autoUpdate;

    /// <summary>Hẹn quét lại thư viện sau khi ngừng gõ đường dẫn thư mục.</summary>
    private System.Timers.Timer? _libraryDebounce;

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
        DownloadVideoCommand = new AsyncCommand(() => DownloadAsync(false), () => !Busy && SelectedVideoFormat is not null);
        DownloadAudioCommand = new AsyncCommand(() => DownloadAsync(true), () => !Busy && SelectedAudioFormat is not null);
        CancelCommand = new Command(Cancel, () => Busy);
        UpdateToolCommand = new AsyncCommand(UpdateToolAsync, () => !Busy && _service.IsAvailable);

        RefreshLibraryCommand = new Command(RefreshLibrary);
        OpenFolderCommand = new Command(OpenFolder);
        PlayCommand = new Command(Play, () => SelectedMedia is not null);
        PlayMediaCommand = new Command<MediaItem>(item => { if (item is not null) PlayMedia(item); });
        DeleteMediaCommand = new Command(DeleteMedia, () => SelectedMedia is not null && !Busy);
        ClosePlayerCommand = new Command(ClosePlayer);
    }

    /// <summary>Danh sách chọn chất lượng video (có hình).</summary>
    public ObservableCollection<VideoFormat> VideoFormats { get; } = new();

    /// <summary>Danh sách chọn chất lượng âm thanh.</summary>
    public ObservableCollection<VideoFormat> AudioFormats { get; } = new();

    /// <summary>Media đã tải về máy trong thư mục lưu.</summary>
    public ObservableCollection<MediaItem> Library { get; } = new();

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
            ScheduleLibraryRefresh();
        }
    }

    /// <summary>
    /// Quét thư viện sau 500ms ngừng gõ - tránh quét đĩa trên mỗi phím
    /// khi người dùng đang sửa đường dẫn.
    /// </summary>
    private void ScheduleLibraryRefresh()
    {
        _libraryDebounce ??= new System.Timers.Timer(500) { AutoReset = false };
        _libraryDebounce.Stop();
        _libraryDebounce.Elapsed -= OnLibraryDebounceElapsed;
        _libraryDebounce.Elapsed += OnLibraryDebounceElapsed;
        _libraryDebounce.Start();
    }

    private void OnLibraryDebounceElapsed(object? sender, System.Timers.ElapsedEventArgs e)
        => System.Windows.Application.Current?.Dispatcher.BeginInvoke(RefreshLibrary);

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

    public VideoFormat? SelectedVideoFormat
    {
        get => _selectedVideoFormat;
        set { _selectedVideoFormat = value; OnPropertyChanged(); RaiseCanExecute(); }
    }

    public VideoFormat? SelectedAudioFormat
    {
        get => _selectedAudioFormat;
        set { _selectedAudioFormat = value; OnPropertyChanged(); RaiseCanExecute(); }
    }

    public MediaItem? SelectedMedia
    {
        get => _selectedMedia;
        set
        {
            _selectedMedia = value;
            OnPropertyChanged();
            RaiseCanExecute();
        }
    }

    /// <summary>File đang mở trong trình phát.</summary>
    public MediaItem? PlayingMedia
    {
        get => _playingMedia;
        private set
        {
            _playingMedia = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PlayingPath));
        }
    }

    public string PlayingPath => _playingMedia?.Path ?? "";

    public bool PlayerVisible
    {
        get => _playerVisible;
        set
        {
            _playerVisible = value;
            OnPropertyChanged();
        }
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
    public System.Windows.Input.ICommand DownloadVideoCommand { get; }
    public System.Windows.Input.ICommand DownloadAudioCommand { get; }
    public System.Windows.Input.ICommand CancelCommand { get; }
    public System.Windows.Input.ICommand UpdateToolCommand { get; }
    public System.Windows.Input.ICommand DefaultFolderCommand { get; }
    public System.Windows.Input.ICommand RefreshLibraryCommand { get; }
    public System.Windows.Input.ICommand OpenFolderCommand { get; }
    public System.Windows.Input.ICommand PlayCommand { get; }
    public System.Windows.Input.ICommand PlayMediaCommand { get; }
    public System.Windows.Input.ICommand DeleteMediaCommand { get; }
    public System.Windows.Input.ICommand ClosePlayerCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? LogAdded;

    /// <summary>Gọi lúc khởi động: kiểm tra phiên bản, tự cập nhật yt-dlp nếu được bật, quét thư viện.</summary>
    public async Task InitializeAsync()
    {
        RefreshLibrary();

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
            VideoFormats.Clear();
            AudioFormats.Clear();
            SelectedVideoFormat = null;
            SelectedAudioFormat = null;
            Title = "";
            _mediaId = "";
            Progress = 0;
            ProgressText = "Đang phân tích...";

            var info = await _service.GetInfoAsync(Url, AddLog, _cts.Token);
            _mediaId = info.Id;
            Title = MangaTitle.Clean(info.Title);

            foreach (var f in info.Formats.Where(f => f.HasVideo))
                VideoFormats.Add(f);

            foreach (var f in info.Formats.Where(f => f.IsAudioOnly))
                AudioFormats.Add(f);

            SelectedVideoFormat = VideoFormats.FirstOrDefault();
            SelectedAudioFormat = AudioFormats.FirstOrDefault();

            var duration = info.Duration is { } d ? TimeSpan.FromSeconds(d).ToString(@"hh\:mm\:ss") : "?";
            AddLog($"[OK] {info.Title} — {VideoFormats.Count} chất lượng video, {AudioFormats.Count} âm thanh, thời lượng {duration}");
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

    /// <summary>Tải video (kèm audio) hoặc chỉ âm thanh theo lựa chọn tương ứng.</summary>
    private async Task DownloadAsync(bool audioOnly)
    {
        var format = audioOnly ? SelectedAudioFormat : SelectedVideoFormat;
        if (format is null)
            return;

        Busy = true;
        _cts = new CancellationTokenSource();
        Progress = 0;
        ProgressText = audioOnly ? "Đang tải âm thanh..." : "Đang tải video...";

        try
        {
            await _service.DownloadAsync(
                Url,
                format,
                EffectiveFolder,
                _mediaId,
                p => { Progress = p; ProgressText = $"Đang tải... {p}%"; },
                AddLog,
                _cts.Token);

            ProgressText = "Hoàn tất";
            AddLog(audioOnly ? "[OK] Đã tải âm thanh xong." : "[OK] Đã tải video xong.");

            // Hiện file vừa tải trong danh sách bên phải.
            RefreshLibrary();
        }
        catch (OperationCanceledException)
        {
            ProgressText = "Đã hủy";
            AddLog("[INFO] Đã hủy tải.");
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

    /// <summary>Quét lại thư mục để cập nhật danh sách media đã tải (không chặn giao diện).</summary>
    public async void RefreshLibrary()
    {
        var selectedPath = SelectedMedia?.Path;
        var folder = EffectiveFolder;

        if (!Directory.Exists(folder))
        {
            Library.Clear();
            return;
        }

        var items = await Task.Run(() => MediaLibrary.Scan(folder));

        if (!string.Equals(folder, EffectiveFolder, StringComparison.OrdinalIgnoreCase))
            return;

        Library.Clear();
        foreach (var item in items)
            Library.Add(item);

        if (selectedPath is not null)
            SelectedMedia = Library.FirstOrDefault(x => x.Path == selectedPath);
    }

    private void OpenFolder()
    {
        if (!Directory.Exists(EffectiveFolder))
        {
            AddLog("[WARN] Thư mục chưa tồn tại: " + EffectiveFolder);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = EffectiveFolder,
            UseShellExecute = true
        });
    }

    private void Play()
    {
        if (SelectedMedia is not null)
            PlayMedia(SelectedMedia);
    }

    /// <summary>Double-click một mục: mở trình phát trong app với file đó.</summary>
    private void PlayMedia(MediaItem item)
    {
        SelectedMedia = item;
        PlayingMedia = item;
        PlayerVisible = true;
        AddLog($"[INFO] Đang phát: {item.FileName}");
    }

    /// <summary>Đóng trình phát và dừng file đang phát.</summary>
    private void ClosePlayer()
    {
        PlayerVisible = false;
        PlayingMedia = null;
    }

    private void DeleteMedia()
    {
        var item = SelectedMedia;
        if (item is null)
            return;

        try
        {
            // Đang phát chính file này thì đóng trình phát trước khi xóa.
            if (PlayingMedia?.Path == item.Path)
            {
                PlayingMedia = null;
                PlayerVisible = false;
            }

            File.Delete(item.Path);
            AddLog("[OK] Đã xóa: " + item.FileName);

            Library.Remove(item);
            SelectedMedia = null;
        }
        catch (Exception ex)
        {
            AddLog("[ERROR] Không xóa được: " + ex.Message);
        }
    }

    private void AddLog(string message) => LogAdded?.Invoke(message);

    /// <summary>Ghi một dòng log từ bên ngoài (trình phát trong View báo lỗi).</summary>
    public void Report(string message) => AddLog(message);

    private void RaiseCanExecute()
    {
        (AnalyzeCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (DownloadVideoCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (DownloadAudioCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (CancelCommand as Command)?.RaiseCanExecuteChanged();
        (UpdateToolCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (PlayCommand as Command)?.RaiseCanExecuteChanged();
        (DeleteMediaCommand as Command)?.RaiseCanExecuteChanged();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
