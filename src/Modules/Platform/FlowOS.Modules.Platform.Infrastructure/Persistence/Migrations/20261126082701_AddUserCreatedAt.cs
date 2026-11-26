// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at_utc",
                schema: "public",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            // AddColumn with a default would stamp every EXISTING account with the migration's own time — an
            // invented registration date. The default is set after, so only rows inserted from now on carry one.
            migrationBuilder.Sql("ALTER TABLE public.\"AspNetUsers\" ALTER COLUMN created_at_utc SET DEFAULT now();");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_created_at_utc",
                schema: "public",
                table: "AspNetUsers",
                column: "created_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_created_at_utc",
                schema: "public",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "created_at_utc",
                schema: "public",
                table: "AspNetUsers");
        }
    }
}
