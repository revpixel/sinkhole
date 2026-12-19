namespace Sinkhole.Core;

public enum Fault
{
    Unreachable,
    TimedOut,
    UntrustedCertificate,
    SecureChannel,
    WrongPassword,
    PasswordNeeded,
    AppPasswordNeeded,
    Busy,
    NotPihole,
    StoredPasswordUnreadable,
    /// <summary>It answered, but won't make this change.</summary>
    Refused,
}

/// <summary>A failure with a message that is safe to show: it never contains the password or session id.</summary>
public sealed class PiholeException(Fault fault, string message, string? fingerprint = null) : Exception(message)
{
    public Fault Fault { get; } = fault;

    /// <summary>SHA-256 of the certificate that was refused, for <see cref="Fault.UntrustedCertificate"/>.</summary>
    public string? Fingerprint { get; } = fingerprint;

    /// <summary>
    /// True when trying again can't help until someone changes something. Retrying a wrong password would also
    /// run into the Pi-hole's login limit.
    /// </summary>
    public bool NeedsAttention => Fault is Fault.UntrustedCertificate or Fault.SecureChannel or Fault.WrongPassword
        or Fault.PasswordNeeded or Fault.AppPasswordNeeded or Fault.StoredPasswordUnreadable;
}
