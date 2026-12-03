using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reparo.Web.Data.Migrations;

/// <inheritdoc />
public partial class StatusChangedAt : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "StatusChangedAtUtc",
            table: "ServiceOrders",
            type: "datetime2",
            nullable: false,
            defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

        // Existing orders: when they entered their current status, from the history.
        migrationBuilder.Sql("""
            UPDATE o SET StatusChangedAtUtc = COALESCE(
                (SELECT MAX(h.AtUtc) FROM dbo.StatusChanges AS h WHERE h.ServiceOrderId = o.Id AND h.[To] = o.Status),
                o.CreatedAtUtc)
            FROM dbo.ServiceOrders AS o;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "StatusChangedAtUtc",
            table: "ServiceOrders");
    }
}
