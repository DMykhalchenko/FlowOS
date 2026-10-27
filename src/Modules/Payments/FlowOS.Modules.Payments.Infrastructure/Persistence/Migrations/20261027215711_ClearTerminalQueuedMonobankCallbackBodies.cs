// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearTerminalQueuedMonobankCallbackBodies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #8695 / INV-PAY-021 — owner ruling 2026-10-27: clear by migration. The domain now discards the
            // body in the terminal transition (QueuedMonobankCallback.DiscardBody), but rows that went
            // terminal before that still hold the ciphertext of a body that can carry the wallet card token.
            // Empty strings, exactly as DiscardBody() writes them — the columns stay NOT NULL. Pending rows
            // are untouched: replay still needs their body.
            migrationBuilder.Sql(
                "UPDATE payments.queued_monobank_callbacks " +
                "SET raw_body_ciphertext = '', x_sign_base64 = '' " +
                "WHERE status <> 'Pending' AND (raw_body_ciphertext <> '' OR x_sign_base64 <> '');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Irreversible by design: the erased ciphertext is not kept anywhere to restore.
        }
    }
}
