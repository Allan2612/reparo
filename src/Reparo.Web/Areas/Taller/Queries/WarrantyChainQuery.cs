using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Queries;

/// <summary>The chain of warranty returns an order belongs to (recursive CTE over ParentOrderId).</summary>
public sealed class WarrantyChainQuery(ReparoDbContext db)
{
    public sealed class ChainRow
    {
        public int Id { get; set; }
        public int? ParentOrderId { get; set; }
        public int Depth { get; set; }
        public string Status { get; set; } = "";
        public DateTime CreatedAtUtc { get; set; }
    }

    /// <summary>Recursive CTE: climbs to the original order, then walks down every warranty return under it.</summary>
    public async Task<(IReadOnlyList<ChainRow> Rows, string Sql)> WarrantyChainAsync(int orderId, CancellationToken ct)
    {
        FormattableString sql = $"""
            WITH up AS (
                SELECT o.Id, o.ParentOrderId, 0 AS Level FROM dbo.ServiceOrders AS o WHERE o.Id = {orderId}
                UNION ALL
                SELECT p.Id, p.ParentOrderId, up.Level + 1 FROM dbo.ServiceOrders AS p JOIN up ON p.Id = up.ParentOrderId
            ), root AS (
                SELECT TOP (1) Id FROM up ORDER BY Level DESC
            ), chain AS (
                SELECT o.Id, o.ParentOrderId, 0 AS Depth FROM dbo.ServiceOrders AS o WHERE o.Id = (SELECT Id FROM root)
                UNION ALL
                SELECT c.Id, c.ParentOrderId, chain.Depth + 1 FROM dbo.ServiceOrders AS c JOIN chain ON c.ParentOrderId = chain.Id
            )
            SELECT chain.Id, chain.ParentOrderId, chain.Depth, o.Status, o.CreatedAtUtc
            FROM chain JOIN dbo.ServiceOrders AS o ON o.Id = chain.Id
            ORDER BY chain.Depth, o.CreatedAtUtc
            """;
        var rows = await db.Database.SqlQuery<ChainRow>(sql).ToListAsync(ct);
        return (rows, SqlText.Show(sql));
    }
}
