// SPDX-License-Identifier: Apache-2.0
using System.Data;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// One-time reclassification (#4644, follow-up to #4638). The PaymentClientIdKind migration cannot read
// crm.clients -- a Payments migration reaching into another module's schema is exactly the crossing
// #4638's review flagged, and it also broke PaymentWebhookEndpointTests, which migrates PaymentsDbContext
// alone and has no crm schema to find (see that migration's own comment). So every existing
// orders/payments/stored_payment_methods row is provisionally 'PlatformActor' by the migration alone.
//
// This job runs once per boot in the Web composition root -- the one layer permitted to see more than one
// module's schema at once (AGENTS.md -- Architecture Rules, and the same shape ProCutoverGrandfatherBackfill
// and PersonalDataProjectionBackfillJob beside it already use) -- and reclassifies a row to 'CrmClient'
// where its client_id actually names a CRM client in the SAME tenant.
//
// Idempotent by construction, not by a marker: a row only matches WHERE client_kind = 'PlatformActor', so a
// row this job already reclassified is excluded from the next run's WHERE clause. Running twice touches
// nothing the first run already caught up.
//
// Runs on every boot, unconditionally, until removed -- the same design its precedents already carry: a
// completion marker would need its own storage and its own staleness question, and an idempotent no-op run
// is cheap. Remove once every resolvable PaymentClientId row has been reclassified -- tracked in #4644.
internal static class ClientKindClassificationBackfillJob
{
    public static async Task<int> RunAsync(
        PaymentsDbContext payments,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        // A payments-only database (PaymentWebhookEndpointTests, and any world that migrates this context
        // alone) has no crm schema to read -- the same case the migration itself guards against, and for
        // the same reason: every row there is already 'PlatformActor' and stays that way, because there is
        // no CRM client to reclassify against.
        if (!await CrmClientsExistsAsync(payments, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        var orders = await payments.Database.ExecuteSqlRawAsync(
            """
            UPDATE payments.orders o
            SET client_kind = 'CrmClient'
            WHERE o.client_kind = 'PlatformActor'
              AND EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = o.client_id AND c.tenant_id = o.tenant_id);
            """,
            cancellationToken).ConfigureAwait(false);

        var paymentRows = await payments.Database.ExecuteSqlRawAsync(
            """
            UPDATE payments.payments p
            SET client_kind = 'CrmClient'
            WHERE p.client_kind = 'PlatformActor'
              AND EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = p.client_id AND c.tenant_id = p.tenant_id);
            """,
            cancellationToken).ConfigureAwait(false);

        var methodRows = await payments.Database.ExecuteSqlRawAsync(
            """
            UPDATE payments.stored_payment_methods m
            SET client_kind = 'CrmClient'
            WHERE m.client_kind = 'PlatformActor'
              AND EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = m.client_id AND c.tenant_id = m.tenant_id);
            """,
            cancellationToken).ConfigureAwait(false);

        var total = orders + paymentRows + methodRows;

        // The reconciliation check the DoD asks for: a number, not an assumption. Every run logs this,
        // including a run that reclassifies nothing -- that silence is itself the signal the backfill has
        // caught up.
        logger.LogInformation(
            "Payment client-kind reclassification: {OrderRows} payments.orders, {PaymentRows} payments.payments, " +
            "{MethodRows} payments.stored_payment_methods row(s) reclassified to CrmClient",
            orders, paymentRows, methodRows);

        return total;
    }

    private static async Task<bool> CrmClientsExistsAsync(PaymentsDbContext payments, CancellationToken cancellationToken)
    {
        var connection = payments.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT to_regclass('crm.clients') IS NOT NULL";
        return (bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }
}
