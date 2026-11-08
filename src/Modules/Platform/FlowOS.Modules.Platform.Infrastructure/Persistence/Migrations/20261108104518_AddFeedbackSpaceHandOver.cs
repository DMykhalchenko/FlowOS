// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackSpaceHandOver : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "context_space_id",
                schema: "platform",
                table: "feedback_submissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "hand_over_allowed",
                schema: "platform",
                table: "feedback_submissions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "handed_over_at_utc",
                schema: "platform",
                table: "feedback_submissions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "context_space_id",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "hand_over_allowed",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "handed_over_at_utc",
                schema: "platform",
                table: "feedback_submissions");
        }
    }
}
