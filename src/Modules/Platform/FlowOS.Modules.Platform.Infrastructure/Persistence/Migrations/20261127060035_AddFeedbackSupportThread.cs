// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackSupportThread : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "support_thread_id",
                schema: "platform",
                table: "feedback_submissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_feedback_submissions_support_thread",
                schema: "platform",
                table: "feedback_submissions",
                column: "support_thread_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_feedback_submissions_support_thread",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "support_thread_id",
                schema: "platform",
                table: "feedback_submissions");
        }
    }
}
