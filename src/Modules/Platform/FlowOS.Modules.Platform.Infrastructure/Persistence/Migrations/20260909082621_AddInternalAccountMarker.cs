// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInternalAccountMarker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "internal_account_reason",
                schema: "public",
                table: "AspNetUsers",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_aspnetusers_internal_account_reason",
                schema: "public",
                table: "AspNetUsers",
                column: "internal_account_reason",
                filter: "internal_account_reason IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_aspnetusers_internal_account_reason",
                schema: "public",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "internal_account_reason",
                schema: "public",
                table: "AspNetUsers");
        }
    }
}
