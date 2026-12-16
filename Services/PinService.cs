using System.Security.Cryptography;
using System.Text;

namespace MangaDownloader.Services;

/// <summary>
/// Khóa PIN bảo vệ phần mềm. PIN được lưu dưới dạng hash + salt (PBKDF2),
/// không bao giờ lưu PIN gốc. Mặc định là 123456 khi chưa đổi.
/// </summary>
public static class PinService
{
    public const string DefaultPin = "123456";
    public const int MaxLength = 6;

    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    /// <summary>Người dùng đã tự đổi PIN (khác mặc định) chưa.</summary>
    public static bool HasCustomPin(AppSettings settings)
        => !string.IsNullOrEmpty(settings.PinHash) && !string.IsNullOrEmpty(settings.PinSalt);

    /// <summary>Kiểm tra PIN nhập vào có đúng không.</summary>
    public static bool Verify(AppSettings settings, string pin)
    {
        if (!HasCustomPin(settings))
            return pin == DefaultPin;

        var salt = Convert.FromBase64String(settings.PinSalt);
        var expected = Convert.FromBase64String(settings.PinHash);
        var actual = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(pin), salt, Iterations, HashAlgorithmName.SHA256, HashSize);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>Đặt PIN mới (tối đa 6 ký tự) và lưu vào settings.</summary>
    public static void SetPin(AppSettings settings, string pin)
    {
        if (string.IsNullOrWhiteSpace(pin) || pin.Length > MaxLength)
            throw new ArgumentException("PIN phải có từ 1 đến 6 ký tự.", nameof(pin));

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(pin), salt, Iterations, HashAlgorithmName.SHA256, HashSize);

        settings.PinSalt = Convert.ToBase64String(salt);
        settings.PinHash = Convert.ToBase64String(hash);
        SettingsService.Save(settings);
    }
}
