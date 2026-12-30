// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.CRM.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230182347_AddClientGuardian : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "guardian_actor_id",
            schema: "crm",
            table: "clients",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_clients_guardian_actor",
            schema: "crm",
            table: "clients",
            column: "guardian_actor_id",
            filter: "\"guardian_actor_id\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_clients_guardian_actor",
            schema: "crm",
            table: "clients");

        migrationBuilder.DropColumn(
            name: "guardian_actor_id",
            schema: "crm",
            table: "clients");
    }
}
