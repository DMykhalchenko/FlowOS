// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OneActiveTelegramBindingPerPerson : Migration
    {
        // THE INDEX CANNOT BE CREATED OVER DATA THAT ALREADY VIOLATES IT (#2685).
        //
        // Nothing has enforced «one active binding per person» until now, so a person who connected a
        // second Telegram account may already have two Active rows. CREATE UNIQUE INDEX over that fails,
        // and the deploy dies on a constraint the code is finally able to honour — a fine invariant,
        // arriving as an outage.
        //
        // So the data is reconciled first, with the same rule the handler now applies: the NEWEST binding
        // is the one the person meant (they connected it last), and every older one is revoked. Same
        // reason code the handler writes, so a row reconciled here is indistinguishable from a row the
        // application itself moved — no forensics later about which path produced it.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE telegram.telegram_identity_bindings b
                SET status = 2,
                    revoked_at_utc = now(),
                    revocation_reason = 'replaced_by_new_telegram_account'
                WHERE b.status = 1
                  AND b.actor_id IS NOT NULL
                  AND EXISTS (
                      SELECT 1
                      FROM telegram.telegram_identity_bindings newer
                      WHERE newer.tenant_id = b.tenant_id
                        AND newer.actor_id = b.actor_id
                        AND newer.status = 1
                        AND (newer.activated_at_utc, newer.id) > (b.activated_at_utc, b.id)
                  );
                """);

            migrationBuilder.DropIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings",
                columns: new[] { "tenant_id", "actor_id" },
                unique: true,
                filter: "actor_id IS NOT NULL AND status = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings",
                columns: new[] { "tenant_id", "actor_id" },
                filter: "actor_id IS NOT NULL AND status = 1");
        }
    }
}
