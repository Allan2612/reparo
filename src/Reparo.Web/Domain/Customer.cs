namespace Reparo.Web.Domain;

public class Customer
{
    public int Id { get; private set; }
    public string Name { get; private set; } = "";

    /// <summary>Digits only, so "8888-1234" and "8888 1234" are the same phone.</summary>
    public string Phone { get; private set; } = "";
    public string? Email { get; private set; }

    private Customer() { } // EF Core

    public Customer(string name, string phone, string? email = null)
    {
        Update(name, phone, email);
    }

    public void Update(string name, string phone, string? email)
    {
        var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("El nombre del cliente es obligatorio.");
        if (digits.Length < 8) throw new DomainException("El teléfono debe tener al menos 8 dígitos.");

        Name = name.Trim();
        Phone = digits;
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
    }

    public bool PhoneEndsWith(string? lastFour) =>
        lastFour is { Length: 4 } && lastFour.All(char.IsAsciiDigit) && Phone.EndsWith(lastFour, StringComparison.Ordinal);
}
