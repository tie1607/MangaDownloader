using System.Windows;
using MangaDownloader.Services;

namespace MangaDownloader.Views;

public partial class ChangePinWindow : Window
{
    private readonly AppSettings _settings;

    public ChangePinWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        Loaded += (_, _) => CurrentBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!PinService.Verify(_settings, CurrentBox.Password))
        {
            ShowError("Mã PIN hiện tại không đúng.");
            return;
        }

        var pin = NewBox.Password;

        if (string.IsNullOrWhiteSpace(pin))
        {
            ShowError("Mã PIN mới không được để trống.");
            return;
        }

        if (pin.Length > PinService.MaxLength)
        {
            ShowError($"Mã PIN tối đa {PinService.MaxLength} ký tự.");
            return;
        }

        if (pin != ConfirmBox.Password)
        {
            ShowError("Mã PIN nhập lại không khớp.");
            return;
        }

        PinService.SetPin(_settings, pin);
        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
