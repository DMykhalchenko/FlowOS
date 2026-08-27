// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherClientActAndProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_client_acts",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edge_kind = table.Column<string>(type: "text", nullable: false),
                    occurrence_ref = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_client_acts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_client_profiles",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    hidden = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_client_profiles", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_client_acts_teacher",
                schema: "relationships",
                table: "teacher_client_acts",
                column: "teacher_actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_teacher_client_acts_triple",
                schema: "relationships",
                table: "teacher_client_acts",
                columns: new[] { "teacher_actor_id", "client_actor_id", "occurrence_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_teacher_client_profiles_pair",
                schema: "relationships",
                table: "teacher_client_profiles",
                columns: new[] { "teacher_actor_id", "client_actor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_client_acts",
                schema: "relationships");

            migrationBuilder.DropTable(
                name: "teacher_client_profiles",
                schema: "relationships");
        }
    }
}
