using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sinkhole.Core;

/// <summary>What is saved on disk. The password is only ever here in protected form.</summary>
public sealed record Settings
{
    public string? Address { get; init; }
    public int RefreshSeconds { get; init; } = RefreshPlan.DefaultSeconds;

    /// <summary>SHA-256 of the one certificate to accept although Windows doesn't trust it.</summary>
    public string? TrustedCertificate { get; init; }
    public string? ProtectedPassword { get; init; }

    /// <summary>Off until asked for: without it SINKHOLE only looks.</summary>
    public bool AllowChanges { get; init; }

    public bool Pinned { get; init; } = true;
    /// <summary>In front of every other window. Wins over <see cref="Pinned"/>.</summary>
    public bool OnTop { get; init; }
    /// <summary>Closing the window leaves SINKHOLE in the notification area. Otherwise it quits.</summary>
    public bool CloseToTray { get; init; } = true;
    public DashboardLayout Dashboard { get; init; } = DashboardLayout.Default;
    public WindowPlace? Window { get; init; }
}

public sealed record WindowPlace(double Left, double Top, double Width, double Height);

/// <summary>Encrypts for the signed-in Windows user. The same purpose is needed to decrypt.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] secret, byte[] purpose);

    /// <exception cref="CryptographicException">Another user, another PC, another purpose, or damaged data.</exception>
    byte[] Unprotect(byte[] data, byte[] purpose);
}

/// <summary>Seals the password to the address and certificate it was entered for.</summary>
public sealed class PasswordVault(ISecretProtector protector)
{
    // Editing the address in the settings file can't send the password somewhere else: it no longer decrypts.
    private static byte[] Purpose(PiholeAddress address, string? certificate) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"sinkhole/password/v1\n{address.Origin}\n{certificate}"));

    public string Seal(string password, PiholeAddress address, string? certificate) =>
        Convert.ToBase64String(protector.Protect(Encoding.UTF8.GetBytes(password), Purpose(address, certificate)));

    /// <returns>An empty string when no password is saved.</returns>
    public string Open(Settings settings, PiholeAddress address)
    {
        if (string.IsNullOrEmpty(settings.ProtectedPassword)) return "";
        try
        {
            var data = Convert.FromBase64String(settings.ProtectedPassword);
            return Encoding.UTF8.GetString(protector.Unprotect(data, Purpose(address, settings.TrustedCertificate)));
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new PiholeException(Fault.StoredPasswordUnreadable,
                "The saved password can't be read for this address. Enter it again in Settings.");
        }
    }
}

public sealed class SettingsFile(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>A missing or damaged file gives the defaults, so the app always starts.</summary>
    public Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new Settings();
            return settings with
            {
                RefreshSeconds = RefreshPlan.Clamp(settings.RefreshSeconds),
                Pinned = settings.Pinned && !settings.OnTop,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // Write beside it, then swap: a crash halfway never leaves half a file.
        var fresh = path + ".new";
        File.WriteAllText(fresh, JsonSerializer.Serialize(settings, Json));
        File.Move(fresh, path, overwrite: true);
    }
}
