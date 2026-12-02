namespace Reparo.Web.Domain;

internal static class Money
{
    /// <summary>Colones with at most two decimals, never negative.</summary>
    public static void EnsureValid(decimal amount, string what)
    {
        if (amount < 0) throw new DomainException($"{what} no puede ser negativo.");
        if (decimal.Round(amount, 2) != amount) throw new DomainException($"{what} admite como máximo 2 decimales.");
    }
}
