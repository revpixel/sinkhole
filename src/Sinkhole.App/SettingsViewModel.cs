using System.IO;
using System.Security.Cryptography;
using System.Windows.Input;
using Sinkhole.Core;

namespace Sinkhole.App;

public sealed record RefreshChoice(int Seconds)
{
    public bool Chosen { get; set; }
    public string Text => Seconds switch { RefreshPlan.Off => "off", < 60 => $"{Seconds} s", _ when Seconds % 60 == 0 => $"{Seconds / 60} min", _ => $"{Seconds} s" };
}

public sealed class SettingsViewModel : Observable
{
    private readonly Settings _saved;
    private readonly PiholeAddress? _savedAddress;
    private readonly PasswordVault _vault;
    private readonly Action<Settings> _save;
    private string _address;
    private string _password = "";
    private bool _noPassword;
    private bool _allowChanges;
    private bool _closeToTray;
    private string? _trusted;
    private string? _offered;
    private string? _message;
    private bool _good;
    private bool _busy;
    private bool _canSaveAnyway;

    public SettingsViewModel(Settings saved, PasswordVault vault, Action<Settings> save, Action close)
    {
        (_saved, _vault, _save) = (saved, vault, save);
        PiholeAddress.TryParse(saved.Address, out _savedAddress);
        FirstRun = _savedAddress is null;
        _address = saved.Address ?? "";
        // An interval that was typed into an earlier version stays available.
        RefreshChoices = [.. new[] { RefreshPlan.Off, 5, 10, 30, 60, 300, saved.RefreshSeconds }.Distinct().Order()
            .Select(s => new RefreshChoice(s) { Chosen = s == saved.RefreshSeconds })];
        _trusted = saved.TrustedCertificate;
        _allowChanges = saved.AllowChanges;
        _closeToTray = saved.CloseToTray;
        Test = new Command(() => _ = CheckAsync(thenSave: false), () => !Busy);
        Save = new Command(() => _ = CheckAsync(thenSave: true), () => !Busy);
        SaveAnyway = new Command(Store, () => !Busy);
        Trust = new Command(() => { SetTrusted(_offered); _ = CheckAsync(thenSave: false); }, () => !Busy);
        Forget = new Command(() => { SetTrusted(null); Edited(); }, () => !Busy);
        Close = new Command(close);
    }

    public Command Test { get; }
    public Command Save { get; }
    public Command SaveAnyway { get; }
    public Command Trust { get; }
    public Command Forget { get; }
    public Command Close { get; }

    public bool FirstRun { get; }
    public bool CanClose => !FirstRun;
    public string Heading => FirstRun ? "Connect your " : "Change the ";
    public string HeadingEnd => FirstRun ? "Pi-hole" : "connection";
    public string SaveText => FirstRun ? "Connect" : "Save";

    public string Address
    {
        get => _address;
        set
        {
            if (!Set(ref _address, value)) return;
            // Trust belongs to one Pi-hole, not to whatever address comes next.
            SetTrusted(SameOrigin ? _saved.TrustedCertificate : null);
            NoPassword = false;
            Edited();
            Changed(nameof(IsPlainHttp), nameof(PasswordHint), nameof(HasSavedPassword));
        }
    }

    /// <summary>Set by the view, because a PasswordBox can't be bound.</summary>
    public string Password { get => _password; set { _password = value; Edited(); } }

    public bool NoPassword
    {
        get => _noPassword;
        set { if (Set(ref _noPassword, value)) { Edited(); Changed(nameof(PasswordHint)); } }
    }

    public IReadOnlyList<RefreshChoice> RefreshChoices { get; }

    public bool AllowChanges { get => _allowChanges; set => Set(ref _allowChanges, value); }
    public bool CloseToTray { get => _closeToTray; set => Set(ref _closeToTray, value); }

    private PiholeAddress? Parsed => PiholeAddress.TryParse(_address, out var a) ? a : null;
    private bool SameOrigin => _savedAddress is not null && Parsed?.Origin == _savedAddress.Origin;

    public bool IsPlainHttp => Parsed is { IsEncrypted: false };
    public bool HasSavedPassword => SameOrigin && _saved.ProtectedPassword is not null;
    public string PasswordHint => NoPassword ? "No password will be sent."
        : HasSavedPassword ? "A password is saved. Leave this blank to keep it."
        : _saved.ProtectedPassword is not null ? "This is a different address, so the saved password won't be used. Enter its password."
        : "An app password is safest, and the only kind that works with two-factor sign-in. Your main password also lets you edit local DNS names. Leave blank if your Pi-hole has none.";

    public bool TrustsCertificate => _trusted is not null;
    private void SetTrusted(string? fingerprint) { _trusted = fingerprint; Changed(nameof(TrustsCertificate)); }

    /// <summary>The fingerprint of a certificate waiting for a yes.</summary>
    private string? Offered { get => _offered; set { _offered = value; Changed(nameof(OfferedText), nameof(HasOffer)); } }
    public bool HasOffer => _offered is not null;
    /// <summary>In groups, which are easier to compare.</summary>
    public string? OfferedText => _offered is null ? null : string.Join(' ', _offered.Chunk(4).Select(c => new string(c)));

    public string? Message { get => _message; private set { Set(ref _message, value); Changed(nameof(HasMessage)); } }
    public bool HasMessage => _message is not null;
    public bool Good { get => _good; private set => Set(ref _good, value); }
    public bool Busy { get => _busy; private set => Set(ref _busy, value); }
    public bool CanSaveAnyway { get => _canSaveAnyway; private set => Set(ref _canSaveAnyway, value); }

    private void Edited() => Show(null, false);

    private void Show(string? message, bool good)
    {
        (Message, Good, CanSaveAnyway) = (message, good, false);
        Offered = null;
    }

    /// <summary>What was typed, or the saved password when the field is blank and the Pi-hole is the same one.</summary>
    private string EffectivePassword() =>
        NoPassword ? "" : Password.Length > 0 ? Password : HasSavedPassword ? _vault.Open(_saved, _savedAddress!) : "";

    private async Task CheckAsync(bool thenSave)
    {
        if (Parsed is not { } address)
        {
            Show("Enter your Pi-hole's address, such as https://pi.hole or https://192.168.1.2.", false);
            return;
        }
        Show("Connecting…", true);
        Busy = true;
        var asked = (_address, _password, _noPassword);
        try
        {
            await using var client = new PiholeClient(address, EffectivePassword(), _trusted);
            var version = await client.CheckAsync();
            // The form was edited meanwhile, so this answer is about something else.
            if (asked != (_address, _password, _noPassword)) return;
            Show(version is null ? "Connected." : $"Connected to Pi-hole {version}.", true);
            if (thenSave) Store();
        }
        catch (PiholeException e)
        {
            if (asked != (_address, _password, _noPassword)) return;
            Show(e.Message, false);
            Offered = e.Fingerprint;
            // The Pi-hole may just be switched off. A refused password or certificate has to be fixed here instead.
            CanSaveAnyway = thenSave && !e.NeedsAttention;
        }
        finally
        {
            Busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void Store()
    {
        if (Parsed is not { } address) return;
        try
        {
            var password = EffectivePassword();
            _save(_saved with
            {
                Address = address.ToString(),
                RefreshSeconds = RefreshChoices.FirstOrDefault(c => c.Chosen)?.Seconds ?? RefreshPlan.DefaultSeconds,
                TrustedCertificate = _trusted,
                AllowChanges = AllowChanges,
                CloseToTray = CloseToTray,
                ProtectedPassword = password.Length > 0 ? _vault.Seal(password, address, _trusted) : null,
            });
        }
        catch (PiholeException e) { Show(e.Message, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Show("The settings couldn't be saved on this PC.", false);
        }
    }
}
