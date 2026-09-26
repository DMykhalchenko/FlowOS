// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParticipantPartOwnPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "own_payment_requested_at",
                schema: "attendance",
                table: "occurrence_parts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "own_payment_settled_at",
                schema: "attendance",
                table: "occurrence_parts",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "own_payment_requested_at",
                schema: "attendance",
                table: "occurrence_parts");

            migrationBuilder.DropColumn(
                name: "own_payment_settled_at",
                schema: "attendance",
                table: "occurrence_parts");
        }
    }
}
