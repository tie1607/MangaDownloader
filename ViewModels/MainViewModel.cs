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
    private readonly TruyenQQService _service = new();
    private readonly DownloadManager _downloadManager;
    private CancellationTokenSource? _cts;

    private string _url = "";
    private string _title = "";
    private string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Manga");
    private decimal? _fromChapter;
    private decimal? _toChapter;
    private bool _createCbz;
    private bool _busy;
    private double _overallProgress;
    private string _overallText = "Chưa bắt đầu";

    public MainViewModel()
    {
        _downloadManager = new DownloadManager(_service);
        AnalyzeCommand = new AsyncCommand(AnalyzeAsync, () => !Busy);
        DownloadCommand = new AsyncCommand(DownloadAsync, () => !Busy && Chapters.Count > 0);
        CancelCommand = new Command(Cancel, () => Busy);
    }

    public ObservableCollection<Chapter> Chapters { get; } = new();

    public string Url { get => _url; set { _url = value; OnPropertyChanged(); } }
    public string Title { get => _title; set { _title = value; OnPropertyChanged(); } }
    public string Folder { get => _folder; set { _folder = value; OnPropertyChanged(); } }
    public decimal? FromChapter { get => _fromChapter; set { _fromChapter = value; OnPropertyChanged(); } }
    public decimal? ToChapter { get => _toChapter; set { _toChapter = value; OnPropertyChanged(); } }
    public bool CreateCbz { get => _createCbz; set { _createCbz = value; OnPropertyChanged(); } }
    public bool Busy { get => _busy; private set { _busy = value; OnPropertyChanged(); RaiseCanExecute(); } }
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
            Chapters.Clear();
            Title = "";
            OverallProgress = 0;
            OverallText = "Đang phân tích...";

            var manga = await _service.AnalyzeAsync(Url, _cts.Token);
            Title = manga.Title;

            foreach (var chapter in manga.Chapters)
                Chapters.Add(chapter);

            if (Chapters.Count > 0)
            {
                FromChapter = Chapters.Min(x => x.Number == int.MaxValue ? 1 : x.Number);
                ToChapter = Chapters.Max(x => x.Number == int.MaxValue ? 1 : x.Number);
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
                Folder,
                fromChapter,
                toChapter,
                CreateCbz,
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

    public sealed class Command : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool>? _canExecute;
        public Command(Action execute, Func<bool>? canExecute = null) { _execute = execute; _canExecute = canExecute; }
        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => _execute();
        public event EventHandler? CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public sealed class AsyncCommand : ICommand
    {
        private readonly Func<Task> _execute;
        private readonly Func<bool>? _canExecute;
        public AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null) { _execute = execute; _canExecute = canExecute; }
        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
        public async void Execute(object? parameter) => await _execute();
        public event EventHandler? CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
