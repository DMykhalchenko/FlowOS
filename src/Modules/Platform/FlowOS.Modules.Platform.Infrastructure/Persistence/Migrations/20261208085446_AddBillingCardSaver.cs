// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingCardSaver : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "accepted_by",
                schema: "platform",
                table: "subscription_accepted_terms",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "saved_by",
                schema: "platform",
                table: "billing_payment_methods",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_payment_methods_saved_by",
                schema: "platform",
                table: "billing_payment_methods",
                column: "saved_by");

            // DEC-429 / #12068 — cards saved before the saver was recorded. A person's own card is theirs (subject_kind 1). Only the owner of a space
            // can start its checkout, so a space's card is the owner's: the owner row, or, where a space has none, its ONE Host who is not an
            // administrator. Several such Hosts cannot be told apart, and the card then keeps no saver.
            migrationBuilder.Sql("""
                UPDATE platform.billing_payment_methods SET saved_by = subject_id WHERE subject_kind = 1;

                UPDATE platform.billing_payment_methods c SET saved_by = m.actor_id
                FROM platform.space_members m
                WHERE c.subject_kind = 0 AND m.tenant_id = c.subject_id AND m.role = 'Owner';

                UPDATE platform.billing_payment_methods c SET saved_by = h.actor_id
                FROM (
                    SELECT u.tenant_id, (array_agg(u."Id"))[1] AS actor_id
                    FROM public."AspNetUsers" u
                    JOIN public."AspNetUserRoles" ur ON ur."UserId" = u."Id"
                    JOIN public."AspNetRoles" r ON r."Id" = ur."RoleId" AND r."Name" = 'Host'
                    WHERE u.tenant_id IS NOT NULL
                      AND NOT EXISTS (SELECT 1 FROM platform.space_members a
                                      WHERE a.tenant_id = u.tenant_id AND a.actor_id = u."Id" AND a.role = 'Administrator')
                    GROUP BY u.tenant_id
                    HAVING count(*) = 1
                ) h
                WHERE c.subject_kind = 0 AND c.saved_by IS NULL AND h.tenant_id = c.subject_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_billing_payment_methods_saved_by",
                schema: "platform",
                table: "billing_payment_methods");

            migrationBuilder.DropColumn(
                name: "accepted_by",
                schema: "platform",
                table: "subscription_accepted_terms");

            migrationBuilder.DropColumn(
                name: "saved_by",
                schema: "platform",
                table: "billing_payment_methods");
        }
    }
}
