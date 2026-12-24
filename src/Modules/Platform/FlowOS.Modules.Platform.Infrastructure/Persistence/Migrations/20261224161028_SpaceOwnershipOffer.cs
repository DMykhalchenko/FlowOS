// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SpaceOwnershipOffer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ownership_offered_at_utc",
                schema: "platform",
                table: "space_members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ownership_offered_by",
                schema: "platform",
                table: "space_members",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_space_members_one_ownership_offer",
                schema: "platform",
                table: "space_members",
                column: "tenant_id",
                unique: true,
                filter: "ownership_offered_at_utc IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_space_members_one_ownership_offer",
                schema: "platform",
                table: "space_members");

            migrationBuilder.DropColumn(
                name: "ownership_offered_at_utc",
                schema: "platform",
                table: "space_members");

            migrationBuilder.DropColumn(
                name: "ownership_offered_by",
                schema: "platform",
                table: "space_members");
        }
    }
}
