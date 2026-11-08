// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMembershipExtensionPayments : Migration
    {
        /// <inheritdoc />
        // ADR-0029: `xmin` is the PostgreSQL system column every table already has, so the scaffolded `xmin` column is left out of CreateTable (the model snapshot still carries the row version).
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "membership_extension_payments",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_membership_extension_payments", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_membership_extension_payments_tenant_membership",
                schema: "memberships",
                table: "membership_extension_payments",
                columns: new[] { "tenant_id", "membership_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "membership_extension_payments",
                schema: "memberships");
        }
    }
}
