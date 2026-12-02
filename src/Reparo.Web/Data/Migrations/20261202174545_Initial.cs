using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Reparo.Web.Data.Migrations;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AspNetRoles",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUsers",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                FullName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                AccessFailedCount = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUsers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Customers",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Customers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "OrderStatuses",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsOpen = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrderStatuses", x => x.Code);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoleClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                table.ForeignKey(
                    name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserRoles",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserTokens",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ServiceOrders",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CustomerId = table.Column<int>(type: "int", nullable: false),
                DeviceType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Brand = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Model = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                SerialNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                ReportedFault = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                Accessories = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                Diagnosis = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                DiagnosisFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                DiagnosisStarted = table.Column<bool>(type: "bit", nullable: false),
                TaxRate = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: false),
                QuoteDecision = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                QuoteDecisionChannel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                QuoteDecidedById = table.Column<string>(type: "nvarchar(450)", nullable: true),
                QuoteDecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                AssignedToId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                WarrantyDays = table.Column<int>(type: "int", nullable: true),
                ParentOrderId = table.Column<int>(type: "int", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                DeliveredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ServiceOrders", x => x.Id);
                table.CheckConstraint("CK_ServiceOrders_Channel", "[QuoteDecisionChannel] IN (N'Web', N'Phone')");
                table.CheckConstraint("CK_ServiceOrders_Decision", "([QuoteDecision] = N'Pending' AND [QuoteDecidedAtUtc] IS NULL AND [QuoteDecisionChannel] IS NULL) OR ([QuoteDecision] <> N'Pending' AND [QuoteDecidedAtUtc] IS NOT NULL AND [QuoteDecisionChannel] IS NOT NULL)");
                table.CheckConstraint("CK_ServiceOrders_DecisionBy", "([QuoteDecisionChannel] = N'Phone' AND [QuoteDecidedById] IS NOT NULL) OR (([QuoteDecisionChannel] IS NULL OR [QuoteDecisionChannel] = N'Web') AND [QuoteDecidedById] IS NULL)");
                table.CheckConstraint("CK_ServiceOrders_Delivered", "([Status] = N'Delivered' AND [DeliveredAtUtc] IS NOT NULL AND [WarrantyDays] IS NOT NULL) OR ([Status] <> N'Delivered' AND [DeliveredAtUtc] IS NULL AND [WarrantyDays] IS NULL)");
                table.CheckConstraint("CK_ServiceOrders_DiagnosisFee", "[DiagnosisFee] >= 0");
                table.CheckConstraint("CK_ServiceOrders_QuoteDecision", "[QuoteDecision] IN (N'Pending', N'Approved', N'Rejected')");
                table.CheckConstraint("CK_ServiceOrders_TaxRate", "[TaxRate] >= 0 AND [TaxRate] < 1");
                table.ForeignKey(
                    name: "FK_ServiceOrders_AspNetUsers_AssignedToId",
                    column: x => x.AssignedToId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ServiceOrders_AspNetUsers_QuoteDecidedById",
                    column: x => x.QuoteDecidedById,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ServiceOrders_Customers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "Customers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ServiceOrders_OrderStatuses_Status",
                    column: x => x.Status,
                    principalTable: "OrderStatuses",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ServiceOrders_ServiceOrders_ParentOrderId",
                    column: x => x.ParentOrderId,
                    principalTable: "ServiceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Payments",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ServiceOrderId = table.Column<int>(type: "int", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ReceivedById = table.Column<string>(type: "nvarchar(450)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Payments", x => x.Id);
                table.CheckConstraint("CK_Payments_Amount", "[Amount] > 0");
                table.CheckConstraint("CK_Payments_Kind", "[Kind] IN (N'Deposit', N'DiagnosisFee', N'Final')");
                table.CheckConstraint("CK_Payments_Method", "[Method] IN (N'Cash', N'Card', N'Sinpe')");
                table.ForeignKey(
                    name: "FK_Payments_AspNetUsers_ReceivedById",
                    column: x => x.ReceivedById,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Payments_ServiceOrders_ServiceOrderId",
                    column: x => x.ServiceOrderId,
                    principalTable: "ServiceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "QuoteLines",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ServiceOrderId = table.Column<int>(type: "int", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Quantity = table.Column<int>(type: "int", nullable: false),
                UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_QuoteLines", x => x.Id);
                table.CheckConstraint("CK_QuoteLines_Kind", "[Kind] IN (N'Part', N'Labor')");
                table.CheckConstraint("CK_QuoteLines_Quantity", "[Quantity] BETWEEN 1 AND 999");
                table.CheckConstraint("CK_QuoteLines_UnitPrice", "[UnitPrice] >= 0");
                table.ForeignKey(
                    name: "FK_QuoteLines_ServiceOrders_ServiceOrderId",
                    column: x => x.ServiceOrderId,
                    principalTable: "ServiceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "StatusChanges",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ServiceOrderId = table.Column<int>(type: "int", nullable: false),
                From = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                To = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ById = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StatusChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_StatusChanges_AspNetUsers_ById",
                    column: x => x.ById,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StatusChanges_ServiceOrders_ServiceOrderId",
                    column: x => x.ServiceOrderId,
                    principalTable: "ServiceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "TrackingAccesses",
            columns: table => new
            {
                ServiceOrderId = table.Column<int>(type: "int", nullable: false),
                PinSalt = table.Column<byte[]>(type: "varbinary(16)", maxLength: 16, nullable: false),
                PinHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                FailedAttempts = table.Column<int>(type: "int", nullable: false),
                LockedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrackingAccesses", x => x.ServiceOrderId);
                table.ForeignKey(
                    name: "FK_TrackingAccesses_ServiceOrders_ServiceOrderId",
                    column: x => x.ServiceOrderId,
                    principalTable: "ServiceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "OrderStatuses",
            columns: new[] { "Code", "IsOpen", "Name", "SortOrder" },
            values: new object[,]
            {
                { "Abandoned", false, "Abandonado", 9 },
                { "AwaitingApproval", true, "Esperando aprobación", 3 },
                { "Cancelled", false, "Cancelada", 8 },
                { "Delivered", false, "Entregado", 7 },
                { "Diagnosing", true, "En diagnóstico", 2 },
                { "InRepair", true, "En reparación", 4 },
                { "Ready", true, "Listo para retirar", 6 },
                { "Received", true, "Recibido", 1 },
                { "WaitingForParts", true, "Esperando repuestos", 5 }
            });

        migrationBuilder.CreateIndex(
            name: "IX_AspNetRoleClaims_RoleId",
            table: "AspNetRoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "AspNetRoles",
            column: "NormalizedName",
            unique: true,
            filter: "[NormalizedName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserClaims_UserId",
            table: "AspNetUserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserLogins_UserId",
            table: "AspNetUserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserRoles_RoleId",
            table: "AspNetUserRoles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "AspNetUsers",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "AspNetUsers",
            column: "NormalizedUserName",
            unique: true,
            filter: "[NormalizedUserName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Customers_Phone",
            table: "Customers",
            column: "Phone");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_AtUtc",
            table: "Payments",
            column: "AtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_ReceivedById",
            table: "Payments",
            column: "ReceivedById");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_ServiceOrderId",
            table: "Payments",
            column: "ServiceOrderId");

        migrationBuilder.CreateIndex(
            name: "IX_QuoteLines_ServiceOrderId",
            table: "QuoteLines",
            column: "ServiceOrderId");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_AssignedToId",
            table: "ServiceOrders",
            column: "AssignedToId");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_CreatedAtUtc",
            table: "ServiceOrders",
            column: "CreatedAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_CustomerId",
            table: "ServiceOrders",
            column: "CustomerId");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_ParentOrderId",
            table: "ServiceOrders",
            column: "ParentOrderId");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_QuoteDecidedById",
            table: "ServiceOrders",
            column: "QuoteDecidedById");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_SerialNumber",
            table: "ServiceOrders",
            column: "SerialNumber");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceOrders_Status_CreatedAtUtc",
            table: "ServiceOrders",
            columns: new[] { "Status", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_StatusChanges_ById",
            table: "StatusChanges",
            column: "ById");

        migrationBuilder.CreateIndex(
            name: "IX_StatusChanges_ServiceOrderId_AtUtc",
            table: "StatusChanges",
            columns: new[] { "ServiceOrderId", "AtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AspNetRoleClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserLogins");

        migrationBuilder.DropTable(
            name: "AspNetUserRoles");

        migrationBuilder.DropTable(
            name: "AspNetUserTokens");

        migrationBuilder.DropTable(
            name: "Payments");

        migrationBuilder.DropTable(
            name: "QuoteLines");

        migrationBuilder.DropTable(
            name: "StatusChanges");

        migrationBuilder.DropTable(
            name: "TrackingAccesses");

        migrationBuilder.DropTable(
            name: "AspNetRoles");

        migrationBuilder.DropTable(
            name: "ServiceOrders");

        migrationBuilder.DropTable(
            name: "AspNetUsers");

        migrationBuilder.DropTable(
            name: "Customers");

        migrationBuilder.DropTable(
            name: "OrderStatuses");
    }
}
