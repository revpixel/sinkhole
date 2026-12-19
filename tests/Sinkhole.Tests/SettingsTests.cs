using System.Security.Cryptography;
using Sinkhole.Core;

namespace Sinkhole.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sinkhole-test-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Stands in for Windows' own protection: like it, the wrong purpose can't decrypt.</summary>
    private sealed class TestProtector : ISecretProtector
    {
        private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
        public byte[] Protect(byte[] secret, byte[] purpose)
        {
            using var aes = new AesGcm(_key, 16);
            var (nonce, cipher, tag) = (RandomNumberGenerator.GetBytes(12), new byte[secret.Length], new byte[16]);
            aes.Encrypt(nonce, secret, cipher, tag, purpose);
            return [.. nonce, .. tag, .. cipher];
        }
        public byte[] Unprotect(byte[] data, byte[] purpose)
        {
            using var aes = new AesGcm(_key, 16);
            var plain = new byte[data.Length - 28];
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, purpose);
            return plain;
        }
    }

    private static PiholeAddress Address(string text)
    {
        Assert.True(PiholeAddress.TryParse(text, out var address));
        return address;
    }

    [Theory]
    [InlineData("pi.hole", "https://pi.hole")]
    [InlineData("  http://pi.hole/admin/login ", "http://pi.hole")]
    [InlineData("HTTPS://PI.HOLE:8443/", "https://pi.hole:8443")]
    [InlineData("https://home.example/dns/admin", "https://home.example/dns")]
    [InlineData("http://user:pass@10.0.0.2/?a=1#b", "http://10.0.0.2")]
    [InlineData("http://[fd00::2]:8080/api/", "http://[fd00::2]:8080")]
    public void Addresses_are_tidied(string typed, string expected) => Assert.Equal(expected, Address(typed).ToString());

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("ftp://pi.hole")]
    [InlineData("file:///c:/x")]
    [InlineData("https://")]
    [InlineData("two words")]
    public void Nonsense_addresses_are_refused(string? typed) => Assert.False(PiholeAddress.TryParse(typed, out _));

    [Fact]
    public void A_saved_password_opens_only_for_its_own_address_and_certificate()
    {
        var vault = new PasswordVault(new TestProtector());
        var home = Address("https://pi.hole");
        var saved = new Settings { TrustedCertificate = "AB", ProtectedPassword = vault.Seal("hunter2", home, "AB") };

        Assert.DoesNotContain("hunter2", saved.ProtectedPassword);
        Assert.Equal("hunter2", vault.Open(saved, home));
        Assert.Equal("hunter2", vault.Open(saved, Address("https://PI.HOLE/admin")));
        foreach (var elsewhere in new[] { "http://pi.hole", "https://pi.hole:8443", "https://pi.hole.evil.example" })
            Assert.Equal(Fault.StoredPasswordUnreadable, Assert.Throws<PiholeException>(() => vault.Open(saved, Address(elsewhere))).Fault);
        Assert.Throws<PiholeException>(() => vault.Open(saved with { TrustedCertificate = "CD" }, home));
        Assert.Throws<PiholeException>(() => vault.Open(saved with { ProtectedPassword = "not base64!" }, home));
        Assert.Equal("", vault.Open(new Settings(), home));
    }

    [Fact]
    public void Settings_survive_a_round_trip_and_damage()
    {
        var path = Path.Combine(_folder, "deeper", "settings.json");
        var file = new SettingsFile(path);
        Assert.Equal(new Settings(), file.Load());

        var settings = new Settings { Address = "https://pi.hole", RefreshSeconds = 60, Pinned = false, OnTop = true, CloseToTray = false, Window = new(-1200, 10, 500, 700) };
        file.Save(settings);
        Assert.Equal(settings, file.Load());

        File.WriteAllText(path, "{ \"RefreshSeconds\": 1 }");
        Assert.True(file.Load().CloseToTray); // also for settings saved before this existed
        Assert.Equal(RefreshPlan.MinSeconds, file.Load().RefreshSeconds);
        File.WriteAllText(path, "{ \"RefreshSeconds\": 0 }");
        Assert.Equal(RefreshPlan.Off, file.Load().RefreshSeconds);
        File.WriteAllText(path, "{ broken");
        Assert.Equal(new Settings(), file.Load());
    }

    [Fact]
    public void Refreshing_slows_down_on_trouble_and_stops_when_it_needs_you()
    {
        var down = new PiholeException(Fault.Unreachable, "");
        Assert.Equal(TimeSpan.FromSeconds(30), RefreshPlan.Next(30, 0, null));
        Assert.Null(RefreshPlan.Next(RefreshPlan.Off, 0, null));
        Assert.Null(RefreshPlan.Next(RefreshPlan.Off, 1, down));
        Assert.Equal(TimeSpan.FromSeconds(60), RefreshPlan.Next(30, 1, down));
        Assert.Equal(TimeSpan.FromSeconds(120), RefreshPlan.Next(30, 2, down));
        Assert.Equal(RefreshPlan.LongestWait, RefreshPlan.Next(30, 500, down));
        Assert.Equal(TimeSpan.FromHours(1), RefreshPlan.Next(3600, 3, down));
        Assert.Null(RefreshPlan.Next(30, 1, new PiholeException(Fault.WrongPassword, "")));
        Assert.Null(RefreshPlan.Next(30, 1, new PiholeException(Fault.UntrustedCertificate, "")));
    }
}
