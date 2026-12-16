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
