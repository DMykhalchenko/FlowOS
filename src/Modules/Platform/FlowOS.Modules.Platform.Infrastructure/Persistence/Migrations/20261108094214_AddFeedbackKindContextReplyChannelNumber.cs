// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackKindContextReplyChannelNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "app_version",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Unspecified");

            migrationBuilder.AddColumn<int>(
                name: "number",
                schema: "platform",
                table: "feedback_submissions",
                type: "integer",
                nullable: false,
                defaultValue: 0)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<string>(
                name: "reply_channel",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Unspecified");

            migrationBuilder.AddColumn<string>(
                name: "screen",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trace_id",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_feedback_submissions_number",
                schema: "platform",
                table: "feedback_submissions",
                column: "number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_feedback_submissions_number",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "app_version",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "reply_channel",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "screen",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "trace_id",
                schema: "platform",
                table: "feedback_submissions");
        }
    }
}
