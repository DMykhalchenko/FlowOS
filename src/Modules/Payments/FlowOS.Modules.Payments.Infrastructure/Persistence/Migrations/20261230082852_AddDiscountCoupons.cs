// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230082852_AddDiscountCoupons : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "discount_coupons",
            schema: "payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false),
                percent = table.Column<int>(type: "integer", nullable: false),
                source_grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: true),
                released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_discount_coupons", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_discount_coupons_order",
            schema: "payments",
            table: "discount_coupons",
            column: "order_id");

        migrationBuilder.CreateIndex(
            name: "ix_discount_coupons_tenant_client",
            schema: "payments",
            table: "discount_coupons",
            columns: new[] { "tenant_id", "client_id" });

        migrationBuilder.CreateIndex(
            name: "uq_discount_coupons_tenant_grant",
            schema: "payments",
            table: "discount_coupons",
            columns: new[] { "tenant_id", "source_grant_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "discount_coupons",
            schema: "payments");
    }
}
