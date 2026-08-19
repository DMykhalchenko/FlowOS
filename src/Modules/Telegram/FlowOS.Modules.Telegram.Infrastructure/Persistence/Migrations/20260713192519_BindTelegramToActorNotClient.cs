// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BindTelegramToActorNotClient : Migration
    {
        // A PLAIN RENAME WOULD HAVE BEEN A SILENT CORRUPTION (#2671).
        //
        // `dotnet ef` generates exactly that for this model change — rename client_id to actor_id — and it
        // is wrong in the worst available way: the column would go on holding CRM CLIENT ids while every
        // reader now reads them as PLATFORM ACTOR ids. Nothing throws. The rows are all still there, the
        // build is green, and each binding quietly points at a person who does not exist. So the values
        // are TRANSLATED (client → the actor that client is linked to), never merely relabelled.
        //
        // This reaches into `crm.clients`, which the module boundary otherwise forbids. It is the one
        // direction that resolves — a client always names the actor behind it; an actor need not have a
        // client — and translating data once is what a migration is FOR. The alternative is orphaning
        // every live binding and making people reconnect without ever being told why.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "telegram",
                table: "telegram_link_codes",
                newName: "actor_id");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "telegram",
                table: "telegram_identity_bindings",
                newName: "actor_id");

            // THE BACKFILL IS GUARDED, BECAUSE THIS CONTEXT ALSO MIGRATES ALONE (#2688).
            //
            // The app migrates every context into ONE database, and Platform (AspNetUsers) and CRM
            // (crm.clients) both run before Telegram — so in the real world the tables below are always
            // there. But `MigrationSmokeTests.Telegram_MigratesCleanly` migrates the Telegram context by
            // ITSELF into an empty database, and there they do not exist: the first version of this
            // migration threw `relation "crm.clients" does not exist` and took main red.
            //
            // A `to_regclass` guard is not a workaround for the test. A Telegram-only database HAS no CRM
            // clients and no accounts, therefore no binding can name one, therefore there is nothing to
            // translate — skipping is the CORRECT behaviour there, and the guard says so out loud instead
            // of depending on a migration order enforced nowhere but Program.cs.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    -- Translate in place: at this point the column still holds a client id.
                    IF to_regclass('crm.clients') IS NOT NULL THEN
                        UPDATE telegram.telegram_identity_bindings b
                        SET actor_id = c.linked_actor_id
                        FROM crm.clients c
                        WHERE c.id = b.actor_id
                          AND c.tenant_id = b.tenant_id
                          AND c.linked_actor_id IS NOT NULL;

                        UPDATE telegram.telegram_link_codes lc
                        SET actor_id = c.linked_actor_id
                        FROM crm.clients c
                        WHERE c.id = lc.actor_id
                          AND c.tenant_id = lc.tenant_id
                          AND c.linked_actor_id IS NOT NULL;
                    END IF;

                    -- Whatever is left names no person: a client that was deleted, or one the studio typed
                    -- in by hand that was never linked to an account. Such a binding cannot receive
                    -- anything, so it is demoted to Pending rather than left ACTIVE with no subject — the
                    -- aggregate's own invariant (Active ⇔ it knows who) must hold in the database too, or
                    -- dispatch picks the row up and fails on it forever.
                    IF to_regclass('public."AspNetUsers"') IS NOT NULL THEN
                        UPDATE telegram.telegram_identity_bindings
                        SET actor_id = NULL, status = 0, activated_at_utc = NULL
                        WHERE actor_id IS NOT NULL
                          AND actor_id NOT IN (SELECT "Id" FROM "AspNetUsers");

                        -- A code that no longer names a person is a credential pointing nowhere:
                        -- redeeming it would bind a Telegram account to nobody. Deleted, not left to expire.
                        DELETE FROM telegram.telegram_link_codes
                        WHERE actor_id NOT IN (SELECT "Id" FROM "AspNetUsers");
                    END IF;
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings",
                columns: new[] { "tenant_id", "actor_id" },
                filter: "actor_id IS NOT NULL AND status = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_telegram_identity_bindings_tenant_actor_active",
                schema: "telegram",
                table: "telegram_identity_bindings");

            // Translate back the way we came, under the same guard as Up — this context down-migrates alone
            // too. A person with no client in this tenant has no client id to go back TO, so down-migrating
            // necessarily drops those bindings. That loss IS the bug this migration exists to fix, restated:
            // the old schema had no way to express a reachable person who is not somebody's customer.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('crm.clients') IS NOT NULL THEN
                        UPDATE telegram.telegram_identity_bindings b
                        SET actor_id = c.id
                        FROM crm.clients c
                        WHERE c.linked_actor_id = b.actor_id
                          AND c.tenant_id = b.tenant_id;

                        UPDATE telegram.telegram_identity_bindings
                        SET actor_id = NULL, status = 0, activated_at_utc = NULL
                        WHERE actor_id IS NOT NULL
                          AND actor_id NOT IN (SELECT id FROM crm.clients);

                        UPDATE telegram.telegram_link_codes lc
                        SET actor_id = c.id
                        FROM crm.clients c
                        WHERE c.linked_actor_id = lc.actor_id
                          AND c.tenant_id = lc.tenant_id;

                        DELETE FROM telegram.telegram_link_codes
                        WHERE actor_id NOT IN (SELECT id FROM crm.clients);
                    END IF;
                END $$;
                """);

            migrationBuilder.RenameColumn(
                name: "actor_id",
                schema: "telegram",
                table: "telegram_link_codes",
                newName: "client_id");

            migrationBuilder.RenameColumn(
                name: "actor_id",
                schema: "telegram",
                table: "telegram_identity_bindings",
                newName: "client_id");
        }
    }
}
