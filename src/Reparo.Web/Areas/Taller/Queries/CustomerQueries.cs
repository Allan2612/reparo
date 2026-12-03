using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Queries;

/// <summary>Finding customers (UNION) and a customer's timeline (UNION ALL), in hand-written, parameterized SQL.</summary>
public sealed class CustomerQueries(ReparoDbContext db)
{
    public sealed class TimelineRow
    {
        public DateTime AtUtc { get; set; }
        public int OrderId { get; set; }
        public string Kind { get; set; } = "";
        public string Detail { get; set; } = "";
        public decimal? Amount { get; set; }
    }

    /// <summary>UNION ALL: a customer's status changes and payments in one timeline.</summary>
    public async Task<(IReadOnlyList<TimelineRow> Rows, string Sql)> CustomerTimelineAsync(int customerId, CancellationToken ct)
    {
        FormattableString sql = $"""
            SELECT h.AtUtc, o.Id AS OrderId, N'Estado' AS Kind, s.Name AS Detail, CAST(NULL AS decimal(18, 2)) AS Amount
            FROM dbo.StatusChanges AS h
            JOIN dbo.ServiceOrders AS o ON o.Id = h.ServiceOrderId
            JOIN dbo.OrderStatuses AS s ON s.Code = h.[To]
            WHERE o.CustomerId = {customerId}
            UNION ALL
            SELECT p.AtUtc, o.Id, N'Pago', p.Method, p.Amount
            FROM dbo.Payments AS p
            JOIN dbo.ServiceOrders AS o ON o.Id = p.ServiceOrderId
            WHERE o.CustomerId = {customerId}
            ORDER BY AtUtc DESC
            """;
        var rows = await db.Database.SqlQuery<TimelineRow>(sql).ToListAsync(ct);
        foreach (var r in rows)
        {
            r.AtUtc = DateTime.SpecifyKind(r.AtUtc, DateTimeKind.Utc);
            if (r.Kind == "Pago" && Enum.TryParse<PaymentMethod>(r.Detail, out var method)) r.Detail = Labels.Of(method);
        }
        return (rows, SqlText.Show(sql));
    }

    public sealed class CustomerMatch
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Phone { get; set; } = "";
    }

    /// <summary>UNION (without duplicates): customers matching by name, by phone, or by a device's serial number.</summary>
    public async Task<(IReadOnlyList<CustomerMatch> Rows, string Sql)> FindCustomersAsync(string text, CancellationToken ct)
    {
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        var byName = SqlText.LikeContains(text.Trim());
        string? byPhone = digits.Length >= 4 ? SqlText.LikeContains(digits) : null;
        var bySerial = SqlText.LikeContains(text.Trim().ToUpperInvariant());
        FormattableString sql = $"""
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c WHERE c.Name LIKE {byName} ESCAPE N'\'
            UNION
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c WHERE c.Phone LIKE {byPhone} ESCAPE N'\'
            UNION
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c
            JOIN dbo.ServiceOrders AS o ON o.CustomerId = c.Id
            WHERE o.SerialNumber LIKE {bySerial} ESCAPE N'\'
            ORDER BY Name
            """;
        var rows = await db.Database.SqlQuery<CustomerMatch>(sql).ToListAsync(ct);
        return (rows, SqlText.Show(sql));
    }
}
