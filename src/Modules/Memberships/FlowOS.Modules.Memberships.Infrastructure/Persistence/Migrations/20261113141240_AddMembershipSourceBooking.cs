// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMembershipSourceBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_booking_id",
                schema: "memberships",
                table: "memberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_memberships_tenant_source_booking",
                schema: "memberships",
                table: "memberships",
                columns: new[] { "tenant_id", "source_booking_id" },
                unique: true,
                filter: "source_booking_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_memberships_tenant_source_booking",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "source_booking_id",
                schema: "memberships",
                table: "memberships");
        }
    }
}
