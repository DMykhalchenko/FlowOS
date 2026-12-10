// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanAudience : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "audience_id",
                schema: "learning_paths",
                table: "learning_paths",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "audience_kind",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "audience_id",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "audience_kind",
                schema: "learning_paths",
                table: "learning_paths");
        }
    }
}
