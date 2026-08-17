using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MangaDownloader.Models;

public sealed class Chapter : INotifyPropertyChanged
{
    private string _status = "Chờ tải";
    private int _downloaded;
    private int _total;

    public string Title { get; init; } = "";
    public string Url { get; init; } = "";

    public decimal Number { get; init; }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public int Downloaded
    {
        get => _downloaded;
        set { _downloaded = value; OnPropertyChanged(); OnPropertyChanged(nameof(Progress)); }
    }

    public int Total
    {
        get => _total;
        set { _total = value; OnPropertyChanged(); OnPropertyChanged(nameof(Progress)); }
    }

    public double Progress => Total <= 0 ? 0 : Downloaded * 100.0 / Total;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
