// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubjectHiding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "subject_hidings",
                schema: "platform",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    catalogue_hidden_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    catalogue_hidden_by = table.Column<Guid>(type: "uuid", nullable: true),
                    account_locked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    account_locked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subject_hidings", x => x.actor_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "subject_hidings",
                schema: "platform");
        }
    }
}
