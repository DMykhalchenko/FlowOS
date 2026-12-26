// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261226174810_AddUserAcceptedDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "accepted_policy_version",
            schema: "public",
            table: "AspNetUsers",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "accepted_terms_version",
            schema: "public",
            table: "AspNetUsers",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "documents_accepted_at",
            schema: "public",
            table: "AspNetUsers",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "accepted_policy_version",
            schema: "public",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "accepted_terms_version",
            schema: "public",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "documents_accepted_at",
            schema: "public",
            table: "AspNetUsers");
    }
}
