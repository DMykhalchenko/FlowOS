// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerCancellationWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cancellation_window_hours",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "integer",
                nullable: false,
                defaultValue: 4);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cancellation_window_hours",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
