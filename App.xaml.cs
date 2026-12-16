using System.Windows;
using MangaDownloader.Services;
using MangaDownloader.Views;

namespace MangaDownloader;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settings = SettingsService.Load();

        // Áp theme đã lưu trước khi cửa sổ chính hiện ra.
        ThemeService.Apply(settings.Theme);

        // Tự tắt khi mọi cửa sổ đóng sẽ giết app ngay lúc cửa sổ khóa đóng,
        // trước khi cửa sổ chính kịp mở - nên tạm tắt cơ chế đó.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Khóa PIN: phải mở khóa trước khi vào phần mềm.
        var lockWindow = new LockWindow(settings);
        if (lockWindow.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();

        // Cửa sổ chính đã mở - quay lại hành vi bình thường.
        ShutdownMode = ShutdownMode.OnMainWindowClose;
    }
}
