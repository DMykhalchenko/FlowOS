// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHidingProjection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hidden_actors",
                schema: "practitioner",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    level = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hidden_actors", x => x.actor_id);
                });

            migrationBuilder.CreateTable(
                name: "hiding_projection_state",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    seeded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hiding_projection_state", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_hidden_actors_level",
                schema: "practitioner",
                table: "hidden_actors",
                column: "level");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hidden_actors",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "hiding_projection_state",
                schema: "practitioner");
        }
    }
}
