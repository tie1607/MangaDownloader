using System.Windows;
using MangaDownloader.Services;
using MangaDownloader.ViewModels;

namespace MangaDownloader.Views;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly MainViewModel _vm;
    private readonly VideoViewModel _videoVm;
    private readonly ReaderViewModel _readerVm;

    public MainWindow()
    {
        InitializeComponent();

        _settings = SettingsService.Load();

        _vm = new MainViewModel(_settings);
        DataContext = _vm;

        _vm.LogAdded += message =>
        {
            Dispatcher.Invoke(() =>
            {
                LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                LogBox.ScrollToEnd();
            });
        };

        _videoVm = new VideoViewModel(_settings);
        VideoTab.DataContext = _videoVm;

        // Khi double-click một mục: hiện ảnh bìa trong app và mở trình phát ngoài.
        _videoVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(VideoViewModel.PlayingMedia))
                ShowPlayingMedia();
        };

        _videoVm.LogAdded += message =>
        {
            Dispatcher.Invoke(() =>
            {
                VideoLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                VideoLogBox.ScrollToEnd();
            });
        };

        _readerVm = new ReaderViewModel(_settings);
        ReaderTab.DataContext = _readerVm;

        // Kiểm tra và tự cập nhật yt-dlp ở background khi mở app.
        Loaded += async (_, _) =>
        {
            await _videoVm.InitializeAsync();
            await _readerVm.InitializeAsync();
        };
    }

    private void ChangePin_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ChangePinWindow(_settings) { Owner = this };
        dialog.ShowDialog();
    }

    // ---------- Thư viện media ----------

    /// <summary>
    /// Hiện ảnh bìa của mục vừa double-click trong tab Video,
    /// rồi mở file bằng trình phát mặc định của Windows.
    /// </summary>
    private async void ShowPlayingMedia()
    {
        var item = _videoVm.PlayingMedia;

        if (item is null)
        {
            PlayerThumbnail.Source = null;
            PlayerThumbnailPlaceholder.Visibility = Visibility.Collapsed;
            return;
        }

        PlayerThumbnail.Source = null;
        ShowPlaceholder(item, "Đang tìm ảnh bìa...");

        // Mở trình phát ngoài ngay, không chờ ảnh bìa.
        OpenExternally(item.Path);

        string? thumbnail = null;
        try
        {
            thumbnail = await ThumbnailProvider.GetAsync(item);
        }
        catch (Exception ex)
        {
            _videoVm.Report("[WARN] Không lấy được ảnh bìa: " + ex.Message);
        }

        // Người dùng có thể đã đóng/chọn mục khác trong lúc chờ.
        if (!ReferenceEquals(_videoVm.PlayingMedia, item))
            return;

        if (thumbnail is not null && TryLoadImage(thumbnail) is { } bitmap)
        {
            PlayerThumbnail.Source = bitmap;
            PlayerThumbnailPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            PlayerThumbnail.Source = null;
            ShowPlaceholder(item, item.Title);
        }
    }

    /// <summary>Nạp ảnh từ file mà không khóa file trên đĩa.</summary>
    private static System.Windows.Media.Imaging.BitmapImage? TryLoadImage(string path)
    {
        try
        {
            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void ShowPlaceholder(MediaItem item, string text)
    {
        PlayerThumbnailPlaceholder.Text = text;
        PlayerThumbnailPlaceholder.Visibility = Visibility.Visible;
    }

    /// <summary>Mở file (video hoặc âm thanh) bằng ứng dụng mặc định của Windows.</summary>
    private void OpenExternally(string path)
    {
        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _videoVm.Report("[ERROR] Không mở được file: " + ex.Message);
        }
    }

    /// <summary>Nút "mở bằng trình phát ngoài" trong khung ảnh bìa.</summary>
    private void OpenExternally_Click(object sender, RoutedEventArgs e)
        => OpenExternally(_videoVm.PlayingMedia?.Path ?? "");

    /// <summary>Double-click một mục trong thư viện -> hiện ảnh bìa và mở trình phát ngoài.</summary>
    private void VideoLibrary_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Chỉ phản hồi double-click trên một dòng dữ liệu (không phải header/nền trống).
        if (e.OriginalSource is not System.Windows.DependencyObject source ||
            System.Windows.Controls.ItemsControl.ContainerFromElement(
                sender as System.Windows.Controls.ItemsControl, source) is not System.Windows.Controls.DataGridRow row ||
            row.Item is not MediaItem item)
            return;

        _videoVm.PlayMediaCommand.Execute(item);
    }

    private void SinglePage_Checked(object sender, RoutedEventArgs e)
    {
        if (_readerVm is not null)
            _readerVm.IsSinglePageMode = true;
    }

    private void ScrollMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_readerVm is not null)
            _readerVm.IsScrollMode = true;
    }

    private async void ScrollPages_ScrollChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if (_readerVm is null || e.VerticalChange == 0)
            return;

        _readerVm.UpdateScrollPosition(e.VerticalOffset, e.ExtentHeight, e.ViewportHeight);

        // Gần cuối thì nạp thêm trang (nạp lười).
        if (e.ExtentHeight - (e.VerticalOffset + e.ViewportHeight) < e.ViewportHeight)
            await _readerVm.LoadMorePagesAsync();
    }

    private void Window_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        // Ctrl + lăn chuột để thu/phóng khi đang ở tab đọc CBZ.
        if (!ReferenceEquals(MainTabs.SelectedItem, ReaderTab))
            return;

        if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0)
            return;

        if (e.Delta > 0)
        {
            if (_readerVm.ZoomInCommand.CanExecute(null))
                _readerVm.ZoomInCommand.Execute(null);
        }
        else
        {
            if (_readerVm.ZoomOutCommand.CanExecute(null))
                _readerVm.ZoomOutCommand.Execute(null);
        }

        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Chỉ xử lý phím khi đang ở tab đọc CBZ.
        if (!ReferenceEquals(MainTabs.SelectedItem, ReaderTab))
            return;

        // Đang gõ trong ô text thì không chặn phím.
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox)
            return;

        switch (e.Key)
        {
            case System.Windows.Input.Key.Left:
                if (_readerVm.PreviousCommand.CanExecute(null))
                    _readerVm.PreviousCommand.Execute(null);
                e.Handled = true;
                break;

            case System.Windows.Input.Key.Right:
                if (_readerVm.NextCommand.CanExecute(null))
                    _readerVm.NextCommand.Execute(null);
                e.Handled = true;
                break;

            case System.Windows.Input.Key.OemPlus:
            case System.Windows.Input.Key.Add:
                if (_readerVm.ZoomInCommand.CanExecute(null))
                    _readerVm.ZoomInCommand.Execute(null);
                e.Handled = true;
                break;

            case System.Windows.Input.Key.OemMinus:
            case System.Windows.Input.Key.Subtract:
                if (_readerVm.ZoomOutCommand.CanExecute(null))
                    _readerVm.ZoomOutCommand.Execute(null);
                e.Handled = true;
                break;

            case System.Windows.Input.Key.D0:
            case System.Windows.Input.Key.NumPad0:
                _readerVm.ResetZoomCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
