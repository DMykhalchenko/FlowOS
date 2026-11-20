// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.CRM;

// #11044 — the one-off half of «the phone of a client is the account's latest» (owner, 20.11): a client linked to an account whose record still holds no phone gets the
// account's CONFIRMED one. The rule that keeps it current from here is Client.SyncAccountPhone on every booking; this fills the rows that no later booking has reached.
//
// Why a job in Web and not SQL in a CRM migration: the account lives in the Identity schema, and no migration in this repository reads another module's schema (the reasoning of
// ClientOriginBackfillJob beside it). The Identity read is handed in as a function so the job states only the CRM side and a test can hold it without an Identity store.
//
// Fills only a BLANK phone: a number a person at the space typed is never touched, and a client who has any phone keeps it (Client.SyncAccountPhone's own guard). An unconfirmed
// account phone is not handed in at all (DEC-133). Once it has run it writes a mark (crm.backfill_runs), so the second start does nothing: by then a space may have cleared a
// phone on purpose. Cross-tenant by construction — every client of every studio — so the scope is TenantScope.Global, entered and disposed here and named in
// TenantScopeGlobalGuardTests.
internal static class ClientAccountPhoneBackfillJob
{
    internal const string RunName = "ClientAccountPhone.Backfill.2026-11-20";

    public static async Task<ClientAccountPhoneBackfillResult?> RunAsync(
        CrmDbContext crm,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, string>>> confirmedPhonesByAccount,
        ITenantContextAccessor tenantAccessor,
        TimeProvider clock,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var globalScope = tenantAccessor.BeginScope(TenantScope.Global);

        if (await crm.BackfillRuns.AnyAsync(r => r.Name == RunName, cancellationToken).ConfigureAwait(false))
        {
            logger.LogInformation("Client account phone backfill (#11044): already done, nothing to do");
            return null;
        }

        var withoutPhone = await crm.Clients
            .Where(c => c.LinkedActorId != null && !c.IsErased && (c.Phone == null || c.Phone == string.Empty))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var accounts = withoutPhone.Select(c => c.LinkedActorId!.Value.Value).Distinct().ToList();
        var phones = accounts.Count == 0
            ? new Dictionary<Guid, string>()
            : await confirmedPhonesByAccount(accounts, cancellationToken).ConfigureAwait(false);

        var filled = 0;
        foreach (var client in withoutPhone)
        {
            if (!phones.TryGetValue(client.LinkedActorId!.Value.Value, out var phone))
                continue;

            var canonical = AccountPhoneKey.TryCreate(phone, out var key) ? key.Value : phone;
            if (client.SyncAccountPhone(canonical))
                filled++;
        }

        var result = new ClientAccountPhoneBackfillResult(withoutPhone.Count, accounts.Count, filled);
        crm.BackfillRuns.Add(new BackfillRun(RunName, clock.GetUtcNow(), result.ToString()));
        await crm.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The reconciliation the task asks for: a number, not an assumption.
        logger.LogInformation(
            "Client account phone backfill (#11044): {Scanned} linked clients without a phone scanned ({Accounts} accounts), {Filled} filled from a confirmed account phone, {Left} left as they were",
            result.Scanned, result.Accounts, result.Filled, result.Scanned - result.Filled);
        return result;
    }
}

internal sealed record ClientAccountPhoneBackfillResult(int Scanned, int Accounts, int Filled)
{
    public override string ToString() => $"scanned {Scanned} clients of {Accounts} accounts: filled {Filled}, left {Scanned - Filled}";
}
