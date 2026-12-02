using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reparo.Web.Data.Migrations;

/// <summary>
/// The balances view (same rules as ServiceOrder.AmountDue, computed in SQL) and the stored procedure that
/// anonymizes customers with no activity in N years (Costa Rica's Ley 8968 on personal data).
/// </summary>
public partial class BalancesViewAndPrivacyProcedure : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR ALTER VIEW dbo.v_OrderBalances AS
            SELECT o.Id AS ServiceOrderId,
                   d.AmountDue,
                   CAST(COALESCE(p.Paid, 0) AS decimal(18, 2)) AS Paid,
                   CAST(d.AmountDue - COALESCE(p.Paid, 0) AS decimal(18, 2)) AS Balance
            FROM dbo.ServiceOrders AS o
            OUTER APPLY (SELECT COALESCE(SUM(l.Quantity * l.UnitPrice), 0) AS Subtotal
                         FROM dbo.QuoteLines AS l WHERE l.ServiceOrderId = o.Id) AS q
            OUTER APPLY (SELECT SUM(pm.Amount) AS Paid
                         FROM dbo.Payments AS pm WHERE pm.ServiceOrderId = o.Id) AS p
            CROSS APPLY (SELECT CAST(CASE
                             WHEN o.QuoteDecision = N'Approved' THEN q.Subtotal + ROUND(q.Subtotal * o.TaxRate, 2)
                             WHEN o.DiagnosisStarted = 1 THEN o.DiagnosisFee
                             ELSE 0 END AS decimal(18, 2)) AS AmountDue) AS d;
            """);

        migrationBuilder.Sql("""
            CREATE OR ALTER PROCEDURE dbo.AnonymizeInactiveCustomers
                @Years int,
                @Now datetime2,
                @Count int OUTPUT
            AS
            BEGIN
                SET NOCOUNT ON;
                UPDATE c
                SET Name = N'Cliente anonimizado', Phone = N'00000000', Email = NULL
                FROM dbo.Customers AS c
                WHERE c.Name <> N'Cliente anonimizado'
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.ServiceOrders AS o
                      WHERE o.CustomerId = c.Id
                        AND (o.UpdatedAtUtc >= DATEADD(year, -@Years, @Now)
                             OR o.Status NOT IN (N'Delivered', N'Cancelled', N'Abandoned')));
                SET @Count = @@ROWCOUNT;
            END
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.AnonymizeInactiveCustomers;");
        migrationBuilder.Sql("DROP VIEW IF EXISTS dbo.v_OrderBalances;");
    }
}
