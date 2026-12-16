using System.Windows;
using System.Windows.Input;
using MangaDownloader.Services;

namespace MangaDownloader.Views;

public partial class LockWindow : Window
{
    private readonly AppSettings _settings;

    public LockWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Loaded += (_, _) => PinBox.Focus();
    }

    private void PinBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            TryUnlock();
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void TryUnlock()
    {
        if (PinService.Verify(_settings, PinBox.Password))
        {
            DialogResult = true;
            return;
        }

        ErrorText.Visibility = Visibility.Visible;
        PinBox.Clear();
        PinBox.Focus();
    }
}
