// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentChargeLateCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "late_cancellation_reason_code",
                schema: "leasing",
                table: "rent_charges",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "late_cancelled_at",
                schema: "leasing",
                table: "rent_charges",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "late_cancellation_reason_code",
                schema: "leasing",
                table: "rent_charges");

            migrationBuilder.DropColumn(
                name: "late_cancelled_at",
                schema: "leasing",
                table: "rent_charges");
        }
    }
}
