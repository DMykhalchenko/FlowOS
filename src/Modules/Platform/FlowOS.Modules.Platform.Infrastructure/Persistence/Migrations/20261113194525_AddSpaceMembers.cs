// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpaceMembers : Migration
    {
        /// <inheritdoc />
        // ADR-0029: `xmin` is the PostgreSQL system column every table already has, so the scaffolded `xmin` column is left out of CreateTable (the model snapshot still carries the row version).
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "space_members",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    invited_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    joined_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_space_members", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_space_members_actor",
                schema: "platform",
                table: "space_members",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_space_members_one_owner",
                schema: "platform",
                table: "space_members",
                column: "tenant_id",
                unique: true,
                filter: "role = 'Owner'");

            migrationBuilder.CreateIndex(
                name: "uq_space_members_tenant_actor",
                schema: "platform",
                table: "space_members",
                columns: new[] { "tenant_id", "actor_id" },
                unique: true);

            // DEC-257 item 3 — the creator of the tenant is the owner. Until this migration a space had one Host and no second person, so a
            // tenant with exactly ONE Host account has an unambiguous creator and gets an Owner row. A tenant with several (seeds, fixtures)
            // gets none: SpaceAuthority reads such a space as «every Host is the owner», so nobody loses an area they held.
            migrationBuilder.Sql(
                """
                INSERT INTO platform.space_members (id, tenant_id, actor_id, role, status, invited_by, created_at_utc, joined_at_utc)
                SELECT gen_random_uuid(), u.tenant_id, u."Id", 'Owner', 'Active', NULL, now(), now()
                FROM public."AspNetUsers" u
                JOIN public."AspNetUserRoles" ur ON ur."UserId" = u."Id"
                JOIN public."AspNetRoles" r ON r."Id" = ur."RoleId" AND r."Name" = 'Host'
                WHERE u.tenant_id IS NOT NULL
                  AND u.tenant_id IN (
                      SELECT u2.tenant_id
                      FROM public."AspNetUsers" u2
                      JOIN public."AspNetUserRoles" ur2 ON ur2."UserId" = u2."Id"
                      JOIN public."AspNetRoles" r2 ON r2."Id" = ur2."RoleId" AND r2."Name" = 'Host'
                      WHERE u2.tenant_id IS NOT NULL
                      GROUP BY u2.tenant_id
                      HAVING count(DISTINCT u2."Id") = 1)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "space_members",
                schema: "platform");
        }
    }
}
