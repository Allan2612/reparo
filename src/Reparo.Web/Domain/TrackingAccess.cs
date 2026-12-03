using System.Security.Cryptography;

namespace Reparo.Web.Domain;

/// <summary>
/// The secret for the public lookup: a 6-character PIN printed on the receipt, stored only as a salted hash.
/// Kept in its own table so failed public attempts never touch the order row (and its RowVersion).
/// Counting attempts and locking happen in the database, atomically (see Data/TrackingGate.cs): counting in
/// memory would let parallel requests each see "0 failures" and never reach the lock.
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

    /// <summary>True when the typed PIN is this order's PIN (case and surrounding spaces ignored). No side effects.</summary>
    public bool Matches(string? pin)
    {
        var normalized = (pin ?? "").Trim().ToUpperInvariant();
        return normalized.Length == PinLength && CryptographicOperations.FixedTimeEquals(Hash(normalized, PinSalt), PinHash);
    }

    /// <summary>
    /// Does the same hashing work as a real check, for lookups of an order that does not exist, so the
    /// response time does not tell whether the code exists.
    /// </summary>
    public static void SpendVerificationTime(string? pin) => Hash((pin ?? "").Trim().ToUpperInvariant(), new byte[16]);

    private static byte[] Hash(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
}
