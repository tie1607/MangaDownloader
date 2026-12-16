namespace MangaDownloader.Services;

/// <summary>
/// So sánh tên file kiểu "tự nhiên": 2.jpg đứng trước 10.jpg.
/// Dùng để sắp xếp đúng thứ tự trang trong file CBZ.
/// </summary>
public sealed class NaturalStringComparer : IComparer<string>
{
    public static readonly NaturalStringComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null)
            return string.Compare(x, y, StringComparison.Ordinal);

        int ix = 0, iy = 0;

        while (ix < x.Length && iy < y.Length)
        {
            if (char.IsDigit(x[ix]) && char.IsDigit(y[iy]))
            {
                var sx = ix;
                var sy = iy;

                while (ix < x.Length && char.IsDigit(x[ix])) ix++;
                while (iy < y.Length && char.IsDigit(y[iy])) iy++;

                var nx = x[sx..ix].TrimStart('0');
                var ny = y[sy..iy].TrimStart('0');

                if (nx.Length != ny.Length)
                    return nx.Length.CompareTo(ny.Length);

                var cmpDigits = string.CompareOrdinal(nx, ny);
                if (cmpDigits != 0)
                    return cmpDigits;
            }
            else
            {
                var cmp = char.ToLowerInvariant(x[ix]).CompareTo(char.ToLowerInvariant(y[iy]));
                if (cmp != 0)
                    return cmp;

                ix++;
                iy++;
            }
        }

        return (x.Length - ix).CompareTo(y.Length - iy);
    }
}
