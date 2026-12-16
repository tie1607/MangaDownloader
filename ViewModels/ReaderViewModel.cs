using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using MangaDownloader.Services;

namespace MangaDownloader.ViewModels;

/// <summary>Một file truyện CBZ trong thư viện.</summary>
public sealed class CbzItem : INotifyPropertyChanged
{
    private string _size = "";

    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public string Folder { get; init; } = "";

    public string Size
    {
        get => _size;
        set { _size = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Nhóm truyện theo thư mục, xổ ra danh sách chapter khi bấm vào.</summary>
public sealed class LibraryGroup : INotifyPropertyChanged
{
    private bool _isExpanded;

    public string FolderPath { get; init; } = "";
    public string Name { get; init; } = "";
    public ObservableCollection<CbzItem> Items { get; } = new();

    public LibraryGroup()
    {
        ToggleCommand = new Command(() => IsExpanded = !IsExpanded);
    }

    public Command ToggleCommand { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;

            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Chevron));
        }
    }

    public string Chevron => _isExpanded ? "▾" : "▸";

    public int Count => Items.Count;

    public string CountText => $"{Items.Count} chapter";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// Trình đọc CBZ: thư viện nhóm theo thư mục truyện, xem từng trang
/// hoặc cuộn dọc liên tục (nạp lười theo nhu cầu).
/// </summary>
public sealed class ReaderViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AppSettings _settings;
    private readonly CbzService _cbz = new();

    private List<LibraryGroup> _allGroups = new();

    private string _folder;
    private string _searchText = "";
    private CbzItem? _selectedItem;
    private BitmapSource? _currentImage;
    private int _pageIndex;
    private int _pageCount;
    private string _pageText = "Chưa mở truyện";
    private string _statusText = "";
    private bool _busy;
    private bool _scrollMode;
    private bool _lockZoom;
    private double _zoomLevel;
    private int _loadVersion;
    private int _loadedPages;
    private bool _loadingMore;

    /// <summary>Giới hạn mức thu/phóng.</summary>
    private const double MinZoom = 0.25;
    private const double MaxZoom = 4.0;
    private const double ZoomStep = 0.25;

    /// <summary>Số trang nạp thêm mỗi lần khi cuộn.</summary>
    private const int PageChunk = 5;

    public ReaderViewModel(AppSettings settings)
    {
        _settings = settings;
        _folder = settings.MangaFolder;
        _scrollMode = settings.ScrollMode;
        _zoomLevel = settings.ZoomLevel <= 0 ? 1 : settings.ZoomLevel;
        _lockZoom = settings.LockZoom;

        BrowseFolderCommand = new Command(BrowseFolder);
        RefreshCommand = new AsyncCommand(RefreshAsync, () => !Busy);
        OpenCommand = new AsyncCommand(OpenSelectedAsync, () => !Busy && SelectedItem is not null);
        PreviousCommand = new Command(() => GoTo(PageIndex - 1), () => !IsScrollMode && PageIndex > 0);
        NextCommand = new Command(() => GoTo(PageIndex + 1), () => !IsScrollMode && PageIndex < PageCount - 1);
        ZoomInCommand = new Command(() => ZoomLevel += ZoomStep, () => !LockZoom && ZoomLevel < MaxZoom - 0.001);
        ZoomOutCommand = new Command(() => ZoomLevel -= ZoomStep, () => !LockZoom && ZoomLevel > MinZoom + 0.001);
        ResetZoomCommand = new Command(() => ZoomLevel = 1, () => !LockZoom);
        PreviousFileCommand = new Command(() => OpenRelative(-1), () => FindFileIndex() > 0);
        NextFileCommand = new Command(() => OpenRelative(+1), () => FindFileIndex() is var i && i >= 0 && i < VisibleChapters.Count() - 1);
        OpenChapterCommand = new Command<CbzItem>(item => { if (item is not null) OpenChapter(item); });
    }

    public ObservableCollection<CbzItem> Files { get; } = new();

    /// <summary>Thư viện nhóm theo thư mục (đã lọc theo ô tìm kiếm).</summary>
    public ObservableCollection<LibraryGroup> Groups { get; } = new();

    /// <summary>Tất cả các trang (dùng cho chế độ cuộn dọc).</summary>
    public ObservableCollection<BitmapSource> AllPages { get; } = new();

    public string Folder
    {
        get => _folder;
        set { _folder = value; OnPropertyChanged(); }
    }

    /// <summary>Từ khóa lọc thư viện.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public CbzItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            _selectedItem = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentTitle));
            RaiseCanExecute();
        }
    }

    /// <summary>Tên truyện/chapter đang chọn.</summary>
    public string CurrentTitle => SelectedItem?.Name ?? "Chưa chọn truyện";

    public BitmapSource? CurrentImage
    {
        get => _currentImage;
        private set { _currentImage = value; OnPropertyChanged(); }
    }

    public int PageIndex
    {
        get => _pageIndex;
        private set { _pageIndex = value; OnPropertyChanged(); }
    }

    public int PageCount
    {
        get => _pageCount;
        private set { _pageCount = value; OnPropertyChanged(); }
    }

    public string PageText
    {
        get => _pageText;
        private set { _pageText = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    public bool Busy
    {
        get => _busy;
        private set { _busy = value; OnPropertyChanged(); RaiseCanExecute(); }
    }

    /// <summary>true = cuộn dọc liên tục, false = xem từng trang.</summary>
    public bool IsScrollMode
    {
        get => _scrollMode;
        set
        {
            if (_scrollMode == value)
                return;

            _scrollMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSinglePageMode));
            OnPropertyChanged(nameof(ReadModeText));
            _settings.ScrollMode = value;
            SettingsService.Save(_settings);
            RaiseCanExecute();
            UpdatePageText();

            if (value)
                _ = LoadAllPagesAsync();
            else
                LoadCurrentPage();
        }
    }

    public bool IsSinglePageMode
    {
        get => !_scrollMode;
        set
        {
            if (value)
                IsScrollMode = false;
        }
    }

    public string ReadModeText => IsScrollMode ? "Cuộn dọc" : "Từng trang";

    /// <summary>Mức thu/phóng hiện tại (1 = 100%).</summary>
    public double ZoomLevel
    {
        get => _zoomLevel;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, MinZoom, MaxZoom), 2);
            if (Math.Abs(_zoomLevel - clamped) < 0.001)
                return;

            _zoomLevel = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ZoomText));
            OnPropertyChanged(nameof(PageScale));
            _settings.ZoomLevel = clamped;
            SettingsService.Save(_settings);
            RaiseCanExecute();
        }
    }

    /// <summary>Khóa cỡ trang: giữ nguyên kích cỡ ảnh, không cho thu/phóng nữa.</summary>
    public bool LockZoom
    {
        get => _lockZoom;
        set
        {
            if (_lockZoom == value)
                return;

            _lockZoom = value;
            OnPropertyChanged();
            _settings.LockZoom = value;
            SettingsService.Save(_settings);
            RaiseCanExecute();
        }
    }

    /// <summary>Hệ số phóng dùng cho ảnh.</summary>
    public double PageScale => ZoomLevel;

    public string ZoomText => $"{ZoomLevel * 100:0}%";

    public Command BrowseFolderCommand { get; }
    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand OpenCommand { get; }
    public Command PreviousCommand { get; }
    public Command NextCommand { get; }
    public Command ZoomInCommand { get; }
    public Command ZoomOutCommand { get; }
    public Command ResetZoomCommand { get; }
    public Command PreviousFileCommand { get; }
    public Command NextFileCommand { get; }
    public Command<CbzItem> OpenChapterCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? LogAdded;

    public async Task InitializeAsync() => await RefreshAsync();

    private IEnumerable<CbzItem> VisibleChapters => Groups.SelectMany(g => g.Items);

    /// <summary>
    /// Thư mục dùng để nhóm: file nằm trong "...\Tên truyện\cbz_files" thì
    /// nhóm theo thư mục truyện cha thay vì "cbz_files".
    /// </summary>
    private static string GroupFolderOf(string folder)
    {
        if (Path.GetFileName(folder).Equals("cbz_files", StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(folder) is { Length: > 0 } parent)
            return parent;

        return folder;
    }

    private int FindFileIndex()
    {
        if (SelectedItem is null)
            return -1;

        var index = 0;
        foreach (var item in VisibleChapters)
        {
            if (ReferenceEquals(item, SelectedItem))
                return index;

            index++;
        }

        return -1;
    }

    private void OpenRelative(int direction)
    {
        var list = VisibleChapters.ToList();
        var index = FindFileIndex();
        var target = index + direction;

        if (index < 0 || target < 0 || target >= list.Count)
            return;

        SelectedItem = list[target];

        if (OpenCommand.CanExecute(null))
            OpenCommand.Execute(null);
    }

    private void BrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Chọn thư mục chứa truyện CBZ",
            InitialDirectory = Directory.Exists(Folder) ? Folder : null,
            Multiselect = false
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            Folder = dialog.FolderName;
            _ = RefreshAsync();
        }
    }

    private async Task RefreshAsync()
    {
        Busy = true;
        StatusText = "Đang quét thư mục...";

        try
        {
            Files.Clear();

            if (!Directory.Exists(Folder))
            {
                StatusText = "Thư mục không tồn tại.";
                _allGroups = new();
                ApplyFilter();
                return;
            }

            var items = await Task.Run(() =>
                Directory.EnumerateFiles(Folder, "*.cbz", SearchOption.AllDirectories)
                    .Select(path => new CbzItem
                    {
                        Path = path,
                        Name = Path.GetFileNameWithoutExtension(path),
                        Folder = Path.GetDirectoryName(path) ?? "",
                        Size = FormatSize(new FileInfo(path).Length)
                    })
                    .OrderBy(x => x.Name, NaturalStringComparer.Instance)
                    .ToList());

            foreach (var item in items)
                Files.Add(item);

            _allGroups = items
                .GroupBy(x => GroupFolderOf(x.Folder))
                .Select(g =>
                {
                    var group = new LibraryGroup
                    {
                        FolderPath = g.Key,
                        Name = Path.GetFileName(g.Key) is { Length: > 0 } name ? name : g.Key
                    };

                    foreach (var item in g.OrderBy(x => x.Name, NaturalStringComparer.Instance))
                        group.Items.Add(item);

                    return group;
                })
                .OrderBy(g => g.Name, NaturalStringComparer.Instance)
                .ToList();

            ApplyFilter();

            StatusText = $"Tìm thấy {Files.Count} file CBZ.";
            LogAdded?.Invoke($"[OK] Quét {Folder}: {Files.Count} file CBZ.");
        }
        catch (Exception ex)
        {
            StatusText = "Lỗi quét thư mục.";
            LogAdded?.Invoke("[ERROR] " + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Lọc thư viện theo từ khóa tìm kiếm.</summary>
    private void ApplyFilter()
    {
        Groups.Clear();

        var query = SearchText?.Trim() ?? "";

        if (query.Length == 0)
        {
            foreach (var group in _allGroups)
                Groups.Add(group);
        }
        else
        {
            foreach (var group in _allGroups)
            {
                var groupMatch = group.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                var matches = group.Items
                    .Where(i => groupMatch || i.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (matches.Count == 0)
                    continue;

                var filtered = new LibraryGroup
                {
                    FolderPath = group.FolderPath,
                    Name = group.Name
                };

                foreach (var item in matches)
                    filtered.Items.Add(item);

                filtered.IsExpanded = true;
                Groups.Add(filtered);
            }
        }

        RaiseCanExecute();
    }

    /// <summary>Mở một chapter được bấm từ danh sách thư viện.</summary>
    public void OpenChapter(CbzItem item)
    {
        SelectedItem = item;

        foreach (var group in Groups)
        {
            if (group.Items.Contains(item))
                group.IsExpanded = true;
        }

        if (OpenCommand.CanExecute(null))
            OpenCommand.Execute(null);
    }

    private async Task OpenSelectedAsync()
    {
        if (SelectedItem is null)
            return;

        Busy = true;

        try
        {
            await Task.Run(() => _cbz.Open(SelectedItem.Path));
            AllPages.Clear();
            _loadVersion++;
            PageCount = _cbz.PageCount;
            PageIndex = 0;

            // Không khóa cỡ trang thì mở truyện mới sẽ thu về vừa khung.
            if (!LockZoom)
                ZoomLevel = 1;

            LoadCurrentPage();
            StatusText = $"Đã mở: {_cbz.FileName}";
            LogAdded?.Invoke($"[OK] Mở {_cbz.FileName} ({PageCount} trang).");

            if (IsScrollMode)
                await LoadAllPagesAsync();
        }
        catch (Exception ex)
        {
            StatusText = "Không mở được file.";
            LogAdded?.Invoke("[ERROR] " + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Bắt đầu nạp các trang cho chế độ cuộn dọc (một loạt đầu tiên).</summary>
    private async Task LoadAllPagesAsync()
    {
        if (PageCount == 0)
            return;

        var version = ++_loadVersion;
        AllPages.Clear();
        _loadedPages = 0;

        await LoadNextChunkAsync(version);
    }

    /// <summary>Nạp thêm trang khi người dùng cuộn gần cuối (nạp lười).</summary>
    public async Task LoadMorePagesAsync()
    {
        if (!IsScrollMode || _loadingMore || _loadedPages >= PageCount)
            return;

        await LoadNextChunkAsync(_loadVersion);
    }

    private async Task LoadNextChunkAsync(int version)
    {
        if (_loadingMore)
            return;

        _loadingMore = true;

        try
        {
            var end = Math.Min(_loadedPages + PageChunk, PageCount);

            for (var i = _loadedPages; i < end; i++)
            {
                var index = i;
                var image = await Task.Run(() => _cbz.LoadPage(index));

                // Đã đổi file / tắt chế độ cuộn trong lúc nạp thì dừng.
                if (version != _loadVersion || !IsScrollMode)
                    return;

                if (image is not null)
                    AllPages.Add(image);

                _loadedPages = i + 1;
            }
        }
        finally
        {
            _loadingMore = false;
        }
    }

    /// <summary>Cập nhật số trang hiện tại theo vị trí cuộn (ước lượng).</summary>
    public void UpdateScrollPosition(double offset, double extent, double viewport)
    {
        if (!IsScrollMode || PageCount == 0 || extent <= viewport)
            return;

        var ratio = Math.Clamp(offset / (extent - viewport), 0, 1);
        var index = (int)Math.Round(ratio * (PageCount - 1));

        if (index == PageIndex)
            return;

        PageIndex = index;
        UpdatePageText();
    }

    private void GoTo(int index)
    {
        if (PageCount == 0)
            return;

        PageIndex = Math.Clamp(index, 0, PageCount - 1);
        LoadCurrentPage();
    }

    private void LoadCurrentPage()
    {
        CurrentImage = _cbz.LoadPage(PageIndex);

        if (CurrentImage is null && PageCount > 0)
            LogAdded?.Invoke($"[WARN] Không xem được trang {PageIndex + 1} (định dạng ảnh không hỗ trợ?).");

        UpdatePageText();
    }

    private void UpdatePageText()
        => PageText = PageCount == 0
            ? "Chưa mở truyện"
            : $"Trang {PageIndex + 1} / {PageCount}  •  {ReadModeText}";

    private void RaiseCanExecute()
    {
        (RefreshCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (OpenCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (PreviousCommand as Command)?.RaiseCanExecuteChanged();
        (NextCommand as Command)?.RaiseCanExecuteChanged();
        (ZoomInCommand as Command)?.RaiseCanExecuteChanged();
        (ZoomOutCommand as Command)?.RaiseCanExecuteChanged();
        (ResetZoomCommand as Command)?.RaiseCanExecuteChanged();
        (PreviousFileCommand as Command)?.RaiseCanExecuteChanged();
        (NextFileCommand as Command)?.RaiseCanExecuteChanged();
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void Dispose() => _cbz.Dispose();
}
