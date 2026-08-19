// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.CRM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClientLinkedActorId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "linked_actor_id",
                schema: "crm",
                table: "clients",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_clients_tenant_linked_actor",
                schema: "crm",
                table: "clients",
                columns: new[] { "tenant_id", "linked_actor_id" },
                unique: true,
                filter: "\"linked_actor_id\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_clients_tenant_linked_actor",
                schema: "crm",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "linked_actor_id",
                schema: "crm",
                table: "clients");
        }
    }
}
