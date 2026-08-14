using System.Windows;
using MangaDownloader.ViewModels;

namespace MangaDownloader.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;

        _vm.LogAdded += message =>
        {
            Dispatcher.Invoke(() =>
            {
                LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
                LogBox.ScrollToEnd();
            });
        };
    }

    private void DefaultFolder_Click(object sender, RoutedEventArgs e)
    {
        FolderTextFallback();
    }

    private void FolderTextFallback()
    {
        _vm.Folder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Manga");
    }
}
