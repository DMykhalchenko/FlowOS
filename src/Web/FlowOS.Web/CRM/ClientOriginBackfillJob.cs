// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.CRM;

// #8286 step 2b — the origin of the clients that predate the field (DEC-277 D27-S1, step 2a added `crm.clients.origin`, null for every existing row).
//
// The rule is by FACTS and by nothing else (the owner, 2026-10-22): a client with a linked account and a booking → «запис» (Booking); a client who bought a membership and has no
// booking → «абонемент» (Membership); everything else stays EMPTY — no chip, never a guess. «Ведучий за телефоном», «гість» and «вручну» are not derived: nothing on a row says them.
//
// Why a job in Web and not SQL in a CRM migration: the facts live in other modules' schemas (`booking.bookings`, `memberships.membership_purchases`). No migration in this repository reads another
// module's schema, and CRM migrates BEFORE Memberships, so such a migration would depend on an order it does not control. Web is the one layer that may see several modules (the same reasoning as
// PersonalDataProjectionBackfillJob and CrmClientPhoneNormalization beside it), so the read happens here, through the modules' own DbContexts, and the write goes through the aggregate.
//
// Idempotent twice over: it fills only an EMPTY origin (a recorded one is never touched, Client.RecordOriginIfUnknown), and once it has run it writes a mark (crm.backfill_runs) so the second
// start does nothing at all — by then a client created with no origin (a seed, an old caller) must not be tagged from a later fact. The mark and the filled rows are one SaveChanges.
//
// What counts as a booking or a purchase: ANY booking of the tenant (a cancelled one still says the person booked; a venue-less booking has no CRM client and is not read) and ANY purchase
// row (a requested one created the client the same way a completed one did, MembershipPurchaseClient.ResolveClientIdAsync). Cross-tenant by construction — every client of every studio — so
// the scope is TenantScope.Global, entered and disposed here and named in TenantScopeGlobalGuardTests.
internal static class ClientOriginBackfillJob
{
    internal const string RunName = "ClientOrigin.Backfill.2026-10-22";

    public static async Task<ClientOriginBackfillResult?> RunAsync(
        CrmDbContext crm,
        BookingDbContext booking,
        MembershipsDbContext memberships,
        ITenantContextAccessor tenantAccessor,
        TimeProvider clock,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var globalScope = tenantAccessor.BeginScope(TenantScope.Global);

        if (await crm.BackfillRuns.AnyAsync(r => r.Name == RunName, cancellationToken).ConfigureAwait(false))
        {
            logger.LogInformation("Client origin backfill (#8286): already done, nothing to do");
            return null;
        }

        var empty = await crm.Clients
            .Where(c => c.Origin == null && !c.IsErased)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // (tenant, client) pairs, read from the MAPPED columns (tenant_id, subject_kind, subject_id) and de-duplicated by the database: a venue-less booking has no tenant and a platform-actor
        // subject has no CRM client (DEC-119), so neither is read — `Booking.ClientId` throws for them and is not a column.
        var booked = (await booking.Bookings
                .Where(b => b.TenantIdOrNull != null && b.SubjectKind == BookingSubjectKind.Client)
                .Select(b => new { Tenant = b.TenantIdOrNull, Client = b.SubjectId })
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(b => (b.Tenant!.Value.Value, b.Client))
            .ToHashSet();

        var purchased = (await memberships.MembershipPurchases
                .Select(p => new { p.TenantId, p.ClientId })
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(p => (p.TenantId.Value, p.ClientId.Value))
            .ToHashSet();

        var byBooking = 0;
        var byMembership = 0;
        foreach (var client in empty)
        {
            var key = (client.TenantId.Value, client.Id.Value);
            var origin = DeriveOrigin(client.LinkedActorId is not null, booked.Contains(key), purchased.Contains(key));
            if (origin is { } found && client.RecordOriginIfUnknown(found))
            {
                if (found == ClientOrigin.Booking)
                    byBooking++;
                else
                    byMembership++;
            }
        }

        var result = new ClientOriginBackfillResult(empty.Count, byBooking, byMembership, empty.Count - byBooking - byMembership);
        crm.BackfillRuns.Add(new BackfillRun(RunName, clock.GetUtcNow(), result.ToString()));
        await crm.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The reconciliation the task asks for: a number, not an assumption.
        logger.LogInformation(
            "Client origin backfill (#8286): {Scanned} clients without an origin scanned — {Booking} «запис», {Membership} «абонемент», {Empty} left empty",
            result.Scanned, result.Booking, result.Membership, result.LeftEmpty);
        return result;
    }

    // The rule, alone, so a test can hold it: a linked account with a booking is «запис»; otherwise a purchase with no booking is «абонемент»; otherwise nothing.
    internal static ClientOrigin? DeriveOrigin(bool linked, bool hasBooking, bool hasPurchase)
    {
        if (linked && hasBooking)
            return ClientOrigin.Booking;

        if (hasPurchase && !hasBooking)
            return ClientOrigin.Membership;

        return null;
    }
}

internal sealed record ClientOriginBackfillResult(int Scanned, int Booking, int Membership, int LeftEmpty)
{
    public override string ToString() => $"scanned {Scanned}: booking {Booking}, membership {Membership}, left empty {LeftEmpty}";
}
