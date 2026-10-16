// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rental_terms",
                schema: "leasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: true),
                    hour_price_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    evening_price_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    evening_from = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    confirmation = table.Column<int>(type: "integer", nullable: false),
                    free_cancel_hours = table.Column<int>(type: "integer", nullable: false),
                    is_rentable = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    free_for_actor_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rental_terms", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "uq_rental_terms_tenant_default",
                schema: "leasing",
                table: "rental_terms",
                column: "tenant_id",
                unique: true,
                filter: "hall_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "uq_rental_terms_tenant_hall",
                schema: "leasing",
                table: "rental_terms",
                columns: new[] { "tenant_id", "hall_id" },
                unique: true,
                filter: "hall_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rental_terms",
                schema: "leasing");
        }
    }
}
