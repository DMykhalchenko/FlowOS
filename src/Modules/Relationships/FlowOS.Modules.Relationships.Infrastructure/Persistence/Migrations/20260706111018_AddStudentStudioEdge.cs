// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentStudioEdge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "student_studio_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    studio_tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_studio_edges", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_student_studio_edges_studio",
                schema: "relationships",
                table: "student_studio_edges",
                column: "studio_tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_student_studio_edges_pair",
                schema: "relationships",
                table: "student_studio_edges",
                columns: new[] { "student_actor_id", "studio_tenant_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "student_studio_edges",
                schema: "relationships");
        }
    }
}
