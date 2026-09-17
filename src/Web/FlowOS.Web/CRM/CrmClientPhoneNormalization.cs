// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.CRM;

// #5795 — brings every stored crm.clients.phone to AccountPhoneKey's canonical E.164 form, once per
// boot, the same shape LegacyPhoneNumberNormalization (#5405) already runs for AspNetUsers.PhoneNumber
// beside it.
//
// Why AccountPhoneKey and not this aggregate's own Contact.PhoneNumber VO: PhoneNumber.NormalizePhone
// only PRESERVES a leading '+' that is already there — it cannot add a missing country code — so a
// value a studio typed as "0501234567" or a bare "380501234567" stays non-canonical forever once it is
// in the column; nothing on the read or write path ever revisits it. #5733's own fix already reuses
// AccountPhoneKey for exactly this reason when copying an account's confirmed phone onto a CRM client
// (CrmAdminClient.GetClientCardAsync) — this job applies the same tool to the rows that fix never
// touches, because it only fills a BLANK Phone and this one already has a value, just not a canonical
// one.
//
// Idempotent and conservative like #5405: a value AccountPhoneKey refuses is left unchanged and logged
// for a person to resolve, never guessed at or dropped.
//
// Cross-tenant by construction — there is no per-tenant entry point for "every client with a phone
// across the whole install", and existing history is scattered across every tenant equally. Confined to
// this job's own call (TenantScope.Global, entered and disposed in one `using`) and named as the
// explicit exception in TenantScopeGlobalGuardTests, matching PersonalDataProjectionBackfillJob.
internal static class CrmClientPhoneNormalization
{
    internal static async Task RunAsync(
        CrmDbContext crm,
        ITenantContextAccessor tenantAccessor,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var globalScope = tenantAccessor.BeginScope(TenantScope.Global);

        // Not erased: an erased client's Phone is already null (Client.Erase) and CanonicalizePhone is a
        // no-op for one anyway — excluded here so it never shows up in the scanned count either.
        var withPhone = await crm.Clients
            .Where(c => c.Phone != null && !c.IsErased)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var normalized = 0;
        var unparseable = 0;

        foreach (var client in withPhone)
        {
            var stored = client.Phone!;

            if (!AccountPhoneKey.TryCreate(stored, out var canonical))
            {
                unparseable++;
                logger.LogWarning(
                    "CRM client {ClientId} (tenant {TenantId}) stores a phone number that is not a valid "
                    + "phone key; left unchanged for a person to resolve (#5795)",
                    client.Id.Value,
                    client.TenantId.Value);
                continue;
            }

            if (canonical.Value == stored)
            {
                continue;
            }

            client.CanonicalizePhone(canonical.Value);
            normalized++;
        }

        if (normalized > 0)
        {
            await crm.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        // The reconciliation check the DoD asks for: a number, not an assumption. Logged on every run,
        // including one that finds nothing left to do.
        logger.LogInformation(
            "CRM client phone normalization (#5795): {Scanned} scanned, {Normalized} canonicalized, "
            + "{Unparseable} left for a person",
            withPhone.Count,
            normalized,
            unparseable);
    }
}
