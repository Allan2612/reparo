using System.Security.Cryptography;

namespace Reparo.Web.Domain;

/// <summary>
/// The secret for the public lookup: a 6-character PIN printed on the receipt, stored only as a salted hash.
/// Kept in its own table so failed public attempts never touch the order row (and its RowVersion).
/// </summary>
public class TrackingAccess
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromDays(1);

    // No 0/O, 1/I/L: the PIN is read off paper.
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int PinLength = 6;
    private const int Iterations = 100_000;

    public int ServiceOrderId { get; private set; }
    public byte[] PinSalt { get; private set; } = [];
    public byte[] PinHash { get; private set; } = [];
    public int FailedAttempts { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }

    internal TrackingAccess() { }

    /// <summary>Sets a new PIN, clears any lock, and returns the PIN in plain text (shown once, on the receipt).</summary>
    internal string Reissue()
    {
        var pin = RandomNumberGenerator.GetString(Alphabet, PinLength);
        PinSalt = RandomNumberGenerator.GetBytes(16);
        PinHash = Hash(pin, PinSalt);
        FailedAttempts = 0;
        LockedUntilUtc = null;
        return pin;
    }

    public bool IsLocked(DateTime nowUtc) => LockedUntilUtc > nowUtc;

    /// <summary>Checks a PIN typed by the customer. Counts failures and locks the lookup after too many.</summary>
    public bool Verify(string? pin, DateTime nowUtc)
    {
        if (IsLocked(nowUtc)) return false;

        var normalized = (pin ?? "").Trim().ToUpperInvariant();
        var ok = normalized.Length == PinLength && CryptographicOperations.FixedTimeEquals(Hash(normalized, PinSalt), PinHash);
        if (ok)
        {
            FailedAttempts = 0;
            return true;
        }

        if (++FailedAttempts >= MaxFailures)
        {
            FailedAttempts = 0;
            LockedUntilUtc = nowUtc + LockTime;
        }
        return false;
    }

    /// <summary>
    /// Does the same hashing work as a real check, for lookups of an order that does not exist, so the
    /// response time does not tell whether the code exists.
    /// </summary>
    public static void SpendVerificationTime(string? pin) => Hash((pin ?? "").Trim().ToUpperInvariant(), new byte[16]);

    private static byte[] Hash(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
}
