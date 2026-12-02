using System.Globalization;

namespace Reparo.Web.Domain;

/// <summary>
/// Public order code, "R-" plus the order number with five digits (R-00142).
/// It is derived from the id, not stored. It is guessable on purpose (it is read over the phone),
/// so public lookups also ask for the last four digits of the customer's phone.
/// </summary>
public static class OrderCode
{
    public static string Format(int id) => $"R-{id.ToString("D5", CultureInfo.InvariantCulture)}";

    /// <summary>Accepts "R-00142", "r00142", "R 142" or "142".</summary>
    public static bool TryParse(string? code, out int id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(code)) return false;

        var s = code.Trim();
        if (s.StartsWith('R') || s.StartsWith('r')) s = s[1..].TrimStart('-', ' ');

        return s.Length is > 0 and <= 9
            && s.All(char.IsAsciiDigit)
            && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out id)
            && id > 0;
    }
}
