// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

// One-time backfill (#4629, follow-up to #4618): the projection is built from outbox rows, and the
// outbox landed in migration 20260712124900. Everything an aggregate did before that date was raised
// and discarded, so the projection knows nothing about it. This fills the hole once, from CURRENT
// module state -- what each aggregate looks like on the day the job runs, not a replay of history
// that no longer exists (PersonalDataRecordOrigin.Backfill).
//
// Idempotent per instance, not merely per actor: the same client can have many bookings, so
// existence is checked per aggregate id (booking_id/entry_id), read back out of the Fields JSON
// already written for that (subject, section) pair -- Described/Backfilled already key a row by
// SubjectId=ClientId, and multiple instances share that key. A second run of this job touches only
// the instances the first run (or a live event since #4618 shipped) did not already cover.
//
// Cross-tenant by construction -- an export must be complete regardless of which studio a person's
// history sits in, and there is no per-tenant entry point that could ever call this. The access is
// confined to this job (TenantScope.Global, entered and disposed here and only here) and named as the
// explicit exception in TenantScopeGlobalGuardTests rather than left to look like an ordinary query.
//
// Lives in the Web composition root, like DisciplineMasteryBackfill and ProCutoverGrandfatherBackfill
// beside it -- the same shape those two state explicitly: Web is the one layer permitted to see more
// than one module's schema at once, and a raw cross-schema read here is that rule's intended use, not
// a violation of it (no module below references another).
//
// Covers every ICarriesPersonalData SECTION that has a current-state equivalent this job can read:
// crm.client, booking.booking, booking.trial, booking.waitlist, attendance.attendance_record. It does
// NOT cover crm.invitation (ClientInvited/Accepted/Revoked) -- that subject is the INVITATION, not the
// client's own current-state fields, and needs its own instance-keyed query the way booking.trial
// needed Booking.IsTrial rather than a guess. Left for a follow-up rather than guessed here.
//
// Runs on every boot, unconditionally, until removed -- the same design ProCutoverGrandfatherBackfill
// and DisciplineMasteryBackfill already carry (their own comments say so): a completion marker would
// need its own storage and its own staleness question, and the per-instance existence check below
// already makes a caught-up run cheap to VERIFY, just not free to ASK. Remove once every pre-outbox
// actor is caught up -- tracked in #4629.
internal static class PersonalDataProjectionBackfillJob
{
    public static async Task<PersonalDataBackfillResult> RunAsync(
        OutboxDbContext outbox,
        CrmDbContext crm,
        BookingDbContext booking,
        AttendanceDbContext attendance,
        ITenantContextAccessor tenantAccessor,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        // Confined to this call: the scope is disposed the moment the job returns, so no request path
        // can inherit it. TenantScopeGlobalGuardTests is the architecture test that keeps this job the
        // only holder.
        //
        // Concurrency: idempotency here is read-then-write, not a unique DB constraint (the table
        // deliberately allows many rows per subject+section -- that's what makes it an event LOG). Two
        // instances of this job racing each other could double-write. FlowOS runs exactly one `web`
        // container by design (AGENTS.md -- Production: "no load balancer... adding one is its own
        // piece of work"), so that race has no live path in any deployed environment; it remains a real
        // risk for two engineers running startup migrations against one shared dev/staging database at
        // once, which is a process discipline question, not one this job can close by itself.
        using var globalScope = tenantAccessor.BeginScope(TenantScope.Global);

        var clients = await BackfillClientsAsync(outbox, crm, cancellationToken).ConfigureAwait(false);
        var bookings = await BackfillBookingsAsync(outbox, booking, cancellationToken).ConfigureAwait(false);
        var trials = await BackfillTrialsAsync(outbox, booking, cancellationToken).ConfigureAwait(false);
        var waitlist = await BackfillWaitlistAsync(outbox, booking, cancellationToken).ConfigureAwait(false);
        var attendanceRecords = await BackfillAttendanceAsync(outbox, attendance, booking, cancellationToken).ConfigureAwait(false);

        var actorsTouched = clients.ActorsTouched
            .Union(bookings.ActorsTouched)
            .Union(trials.ActorsTouched)
            .Union(waitlist.ActorsTouched)
            .Union(attendanceRecords.ActorsTouched)
            .Count();

        var result = new PersonalDataBackfillResult(
            actorsTouched,
            clients.RowsWritten,
            bookings.RowsWritten,
            trials.RowsWritten,
            waitlist.RowsWritten,
            attendanceRecords.RowsWritten);

        // The reconciliation check the DoD asks for: a number, not an assumption. Every run logs this,
        // including a run that finds nothing left to do -- that silence is itself the signal that the
        // backfill has caught up. crm.invitation is deliberately absent from this line, not silently
        // rolled into another count -- see the class remarks.
        logger.LogInformation(
            "Personal-data projection backfill: {ActorsTouched} actor(s), " +
            "{ClientRows} crm.client, {BookingRows} booking.booking, {TrialRows} booking.trial, " +
            "{WaitlistRows} booking.waitlist, {AttendanceRows} attendance.attendance_record row(s) written",
            result.ActorsTouched, result.ClientRowsWritten, result.BookingRowsWritten, result.TrialRowsWritten,
            result.WaitlistRowsWritten, result.AttendanceRowsWritten);

        return result;
    }

    private static async Task<ModuleBackfillResult> BackfillClientsAsync(
        OutboxDbContext outbox, CrmDbContext crm, CancellationToken cancellationToken)
    {
        const string section = "crm.client";
        var actors = new HashSet<(Guid Tenant, Guid Client)>();
        var written = 0;

        // Not erased: an erased client's current state IS the erasure (placeholder name/email), so there
        // is nothing truthful left to backfill -- see Client.Erase and ClientDataErased.
        var candidates = await crm.Clients
            .Where(c => !c.IsErased)
            .Select(c => new { c.TenantId, ClientId = c.Id.Value, c.FirstName, c.LastName, c.Email, c.RelationshipStartedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var group in candidates.GroupBy(c => c.TenantId))
        {
            // NOT "does a crm.client row exist" -- ClientInactivated also describes into this exact
            // section (status/occurred_at only, no name or email), so a client inactivated after #4618
            // shipped but created before the outbox would already have ONE row here and this job would
            // wrongly read that as "already backfilled", permanently losing their name and email from
            // every future export. The marker is "email", the one field only the CREATE shape carries.
            var known = await LoadClientsWithFieldAsync(outbox, group.Key, section, "email", cancellationToken)
                .ConfigureAwait(false);

            foreach (var c in group)
            {
                actors.Add((group.Key.Value, c.ClientId));

                if (known.Contains(c.ClientId))
                {
                    continue;
                }

                var fields = new DescribedPersonalData();
                fields.About(PersonalDataSubject.Client(group.Key, c.ClientId), section)
                    .Field("first_name", c.FirstName)
                    .Field("last_name", c.LastName)
                    .Field("email", c.Email)
                    .Field("created_at", c.RelationshipStartedAt);

                foreach (var entry in fields.Entries)
                {
                    outbox.PersonalDataRecords.Add(PersonalDataRecord.Backfilled(
                        entry.Subject, entry.Section, entry.ToJson(), c.RelationshipStartedAt));
                    written++;
                }
            }
        }

        await outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModuleBackfillResult(actors, written);
    }

    private static async Task<ModuleBackfillResult> BackfillBookingsAsync(
        OutboxDbContext outbox, BookingDbContext booking, CancellationToken cancellationToken)
    {
        const string section = "booking.booking";
        var actors = new HashSet<(Guid Tenant, Guid Client)>();
        var written = 0;

        // #6546 — a venue-less booking (platform-actor subject, DEC-119/#5158) has no tenant, so Booking.TenantId
        // throws for one by construction. The WHERE below excludes every such row at the database level, on the
        // mapped, non-throwing TenantIdOrNull column, BEFORE any throwing property is projected.
        //
        // #7480 — a tenant-bearing row is no longer always a Client: a practitioner's class in a rented hall carries
        // the hall's tenant AND the student's PlatformActor, and Booking.ClientId throws for it. So the projection
        // reads the mapped SubjectKind/SubjectId, and the person is filed under the subject the live events use
        // (BookingSubject.ToPersonalDataSubject) — an Actor, never a studio Client of a hall with no CRM record.
        var candidates = await booking.Bookings
            .Where(b => b.TenantIdOrNull != null)
            .Select(b => new
            {
                TenantId = b.TenantIdOrNull!.Value,
                b.SubjectKind,
                b.SubjectId,
                BookingId = b.Id.Value,
                SlotId = b.SlotId.Value,
                b.Status,
                b.RequestedAtUtc,
                b.ConfirmedAtUtc,
                b.CancelledAtUtc,
                b.CancellationReasonCode,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var knownActorBookings = await LoadKnownActorInstanceIdsAsync(outbox, section, "booking_id", cancellationToken)
            .ConfigureAwait(false);

        foreach (var byTenant in candidates.GroupBy(b => b.TenantId))
        {
            var tenantId = byTenant.Key;
            var knownByClient = await LoadKnownInstanceIdsByClientAsync(
                    outbox, PersonalDataSubjectKind.Client, tenantId, section, "booking_id", cancellationToken)
                .ConfigureAwait(false);

            foreach (var b in byTenant)
            {
                var subject = new BookingSubject(b.SubjectKind, b.SubjectId).ToPersonalDataSubject(tenantId);
                var known = subject.Kind == PersonalDataSubjectKind.Client
                    ? knownByClient.TryGetValue(b.SubjectId, out var clientIds) ? clientIds : []
                    : knownActorBookings.TryGetValue(b.SubjectId, out var actorIds) ? actorIds : [];

                if (subject.Kind == PersonalDataSubjectKind.Client)
                {
                    actors.Add((tenantId.Value, b.SubjectId));
                }

                if (known.Contains(b.BookingId))
                {
                    continue;
                }

                // The field SET per status mirrors the live event for that status exactly
                // (BookingCreated/BookingConfirmed/BookingCancelled), not a superset or a guess: a
                // Confirmed row carries is_trial (BookingConfirmed does, BookingCancelled never did),
                // a Cancelled row carries reason_code (BookingCancelled does, BookingConfirmed never
                // did) -- mixing the two would make a backfilled row look shaped differently from the
                // live rows around it for no reason the domain ever had.
                var described = new DescribedPersonalData();
                DateTimeOffset occurredAt;

                switch (b.Status)
                {
                    case BookingStatus.Cancelled:
                        occurredAt = b.CancelledAtUtc ?? b.RequestedAtUtc;
                        described.About(subject, section)
                            .Field("booking_id", b.BookingId.ToString())
                            .Field("slot_id", b.SlotId.ToString())
                            .Field("status", "Cancelled")
                            .Field("reason_code", b.CancellationReasonCode ?? "unknown")
                            .Field("occurred_at", occurredAt);
                        break;
                    case BookingStatus.Confirmed:
                        occurredAt = b.ConfirmedAtUtc ?? b.RequestedAtUtc;
                        described.About(subject, section)
                            .Field("booking_id", b.BookingId.ToString())
                            .Field("slot_id", b.SlotId.ToString())
                            .Field("status", "Confirmed")
                            // The trial FLAG is on the aggregate (IsTrial); we do not read it here
                            // because Confirmed is the same field shape BookingConfirmed writes and
                            // that event never carried is_trial as a top-level field on this section
                            // either -- see BackfillTrialsAsync for the trial claim, in its own section.
                            .Field("occurred_at", occurredAt);
                        break;
                    default:
                        occurredAt = b.RequestedAtUtc;
                        described.About(subject, section)
                            .Field("booking_id", b.BookingId.ToString())
                            .Field("slot_id", b.SlotId.ToString())
                            .Field("status", "Created")
                            .Field("occurred_at", occurredAt);
                        break;
                }

                foreach (var entry in described.Entries)
                {
                    outbox.PersonalDataRecords.Add(PersonalDataRecord.Backfilled(
                        entry.Subject, entry.Section, entry.ToJson(), occurredAt));
                    written++;
                }
            }
        }

        await outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModuleBackfillResult(actors, written);
    }

    private static async Task<ModuleBackfillResult> BackfillTrialsAsync(
        OutboxDbContext outbox, BookingDbContext booking, CancellationToken cancellationToken)
    {
        const string section = "booking.trial";
        var actors = new HashSet<(Guid Tenant, Guid Client)>();
        var written = 0;

        var candidates = await booking.Bookings
            .Where(b => b.IsTrial)
            .Select(b => new
            {
                b.TenantId,
                ClientId = b.ClientId.Value,
                BookingId = b.Id.Value,
                SlotId = b.SlotId.Value,
                b.IsDiscountedTrial,
                b.RequestedAtUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var byTenant in candidates.GroupBy(b => b.TenantId))
        {
            var tenantId = byTenant.Key;
            var knownByClient = await LoadKnownInstanceIdsByClientAsync(
                    outbox, PersonalDataSubjectKind.Client, tenantId, section, "booking_id", cancellationToken)
                .ConfigureAwait(false);

            foreach (var group in byTenant.GroupBy(b => b.ClientId))
            {
                var clientId = group.Key;
                var known = knownByClient.TryGetValue(clientId, out var ids) ? ids : [];

                foreach (var b in group)
                {
                    actors.Add((tenantId.Value, clientId));

                    if (known.Contains(b.BookingId))
                    {
                        continue;
                    }

                    var described = new DescribedPersonalData();
                    described.About(PersonalDataSubject.Client(tenantId, clientId), section)
                        .Field("booking_id", b.BookingId.ToString())
                        .Field("slot_id", b.SlotId.ToString())
                        .Field("is_discounted", b.IsDiscountedTrial ? "true" : "false")
                        .Field("occurred_at", b.RequestedAtUtc);

                    foreach (var entry in described.Entries)
                    {
                        outbox.PersonalDataRecords.Add(PersonalDataRecord.Backfilled(
                            entry.Subject, entry.Section, entry.ToJson(), b.RequestedAtUtc));
                        written++;
                    }
                }
            }
        }

        await outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModuleBackfillResult(actors, written);
    }

    private static async Task<ModuleBackfillResult> BackfillWaitlistAsync(
        OutboxDbContext outbox, BookingDbContext booking, CancellationToken cancellationToken)
    {
        const string section = "booking.waitlist";
        var actors = new HashSet<(Guid Tenant, Guid Client)>();
        var written = 0;

        // DEC-282 (#8781) — this section files an entry under its CLIENT. An actor's entry (a practitioner's class in a hall) cannot exist before
        // the column that carries it, so there is nothing of theirs to backfill; `ClientId` is a computed view EF cannot project, SubjectId is the column.
        var candidates = await booking.WaitlistEntries
            .Where(e => e.SubjectKind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client)
            .Select(e => new
            {
                e.TenantId,
                ClientId = e.SubjectId,
                EntryId = e.Id.Value,
                SlotId = e.SlotId.Value,
                e.Status,
                e.JoinedAtUtc,
                e.PromotedAtUtc,
                e.RemovedAtUtc,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var byTenant in candidates.GroupBy(e => e.TenantId))
        {
            var tenantId = byTenant.Key;
            var knownByClient = await LoadKnownInstanceIdsByClientAsync(
                    outbox, PersonalDataSubjectKind.Client, tenantId, section, "entry_id", cancellationToken)
                .ConfigureAwait(false);

            foreach (var group in byTenant.GroupBy(e => e.ClientId))
            {
                var clientId = group.Key;
                var known = knownByClient.TryGetValue(clientId, out var ids) ? ids : [];

                foreach (var e in group)
                {
                    actors.Add((tenantId.Value, clientId));

                    if (known.Contains(e.EntryId))
                    {
                        continue;
                    }

                    var (status, occurredAt) = e.Status switch
                    {
                        WaitlistStatus.Promoted => ("Promoted", e.PromotedAtUtc ?? e.JoinedAtUtc),
                        WaitlistStatus.Accepted => ("PromotionAccepted", e.PromotedAtUtc ?? e.JoinedAtUtc),
                        // A removal this job cannot date more precisely than "current state" -- the
                        // promotion window that would say WHY (expired vs. cancelled by the client) is
                        // event history that predates the outbox and no longer exists.
                        WaitlistStatus.Removed => ("Removed", e.RemovedAtUtc ?? e.JoinedAtUtc),
                        _ => ("Created", e.JoinedAtUtc),
                    };

                    var described = new DescribedPersonalData();
                    described.About(PersonalDataSubject.Client(tenantId, clientId), section)
                        .Field("entry_id", e.EntryId.ToString())
                        .Field("slot_id", e.SlotId.ToString())
                        .Field("status", status)
                        .Field("occurred_at", occurredAt);

                    foreach (var entry in described.Entries)
                    {
                        outbox.PersonalDataRecords.Add(PersonalDataRecord.Backfilled(
                            entry.Subject, entry.Section, entry.ToJson(), occurredAt));
                        written++;
                    }
                }
            }
        }

        await outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModuleBackfillResult(actors, written);
    }

    private static async Task<ModuleBackfillResult> BackfillAttendanceAsync(
        OutboxDbContext outbox, AttendanceDbContext attendance, BookingDbContext booking, CancellationToken cancellationToken)
    {
        const string section = "attendance.attendance_record";
        var actors = new HashSet<(Guid Tenant, Guid Client)>();
        var written = 0;

        // Pending carries nothing worth exporting yet -- AttendanceMarked only fires on Present/NoShow,
        // so a Pending record has no event-shaped counterpart to backfill either.
        var candidates = await attendance.AttendanceRecords
            .Where(r => r.Status != FlowOS.Modules.Attendance.Domain.ValueObjects.AttendanceStatus.Pending)
            .Select(r => new { r.TenantId, ClientId = r.ClientId.Value, BookingId = r.BookingId.Value, r.Status })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // AttendanceRecord carries no timestamp of its own -- the moment it reached this status predates
        // the outbox and left nothing on the entity. Its booking does: ConfirmedAtUtc (the class the
        // attendance is about) falling back to RequestedAtUtc, the same anchor BackfillBookingsAsync uses
        // for a Confirmed row. UtcNow (the day the job ran) would misdate every row here relative to every
        // other section's real historical timestamps (review, #4629).
        var bookingTimestamps = await booking.Bookings
            .Select(b => new { BookingId = b.Id.Value, b.ConfirmedAtUtc, b.RequestedAtUtc })
            .ToDictionaryAsync(b => b.BookingId, cancellationToken)
            .ConfigureAwait(false);

        foreach (var byTenant in candidates.GroupBy(r => r.TenantId))
        {
            var tenantId = byTenant.Key;

            // Keyed by booking_id, mirroring AttendanceMarked.Describe -- one attendance record per
            // booking, and the event never carried its own attendance_id (#4639).
            var knownByClient = await LoadKnownInstanceIdsByClientAsync(
                    outbox, PersonalDataSubjectKind.Client, tenantId, section, "booking_id", cancellationToken)
                .ConfigureAwait(false);

            foreach (var group in byTenant.GroupBy(r => r.ClientId))
            {
                var clientId = group.Key;
                var known = knownByClient.TryGetValue(clientId, out var ids) ? ids : [];

                foreach (var r in group)
                {
                    actors.Add((tenantId.Value, clientId));

                    if (known.Contains(r.BookingId))
                    {
                        continue;
                    }

                    var occurredAt = bookingTimestamps.TryGetValue(r.BookingId, out var b)
                        ? b.ConfirmedAtUtc ?? b.RequestedAtUtc
                        : DateTimeOffset.UtcNow;

                    var described = new DescribedPersonalData();
                    described.About(PersonalDataSubject.Client(tenantId, clientId), section)
                        .Field("booking_id", r.BookingId.ToString())
                        .Field("status", r.Status.ToString())
                        .Field("occurred_at", occurredAt);

                    foreach (var entry in described.Entries)
                    {
                        outbox.PersonalDataRecords.Add(PersonalDataRecord.Backfilled(
                            entry.Subject, entry.Section, entry.ToJson(), occurredAt));
                        written++;
                    }
                }
            }
        }

        await outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModuleBackfillResult(actors, written);
    }

    // Not every row in a (subject, section) group carries the same fields -- crm.client is written by
    // BOTH ClientCreated (name/email/created_at) and ClientInactivated (status only), sharing the same
    // section. So "known" here means "has a row carrying markerField", not merely "has a row" -- the
    // distinction LoadKnownSubjectsAsync used to skip, which was the actual defect (#4629 review).
    private static async Task<HashSet<Guid>> LoadClientsWithFieldAsync(
        OutboxDbContext outbox,
        FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId,
        string section,
        string markerField,
        CancellationToken cancellationToken)
    {
        var rows = await outbox.PersonalDataRecords
            .Where(r => r.SubjectKind == PersonalDataSubjectKind.Client && r.SubjectTenantId == tenantId && r.Section == section)
            .Select(r => new { r.SubjectId, r.Fields })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var known = new HashSet<Guid>();
        foreach (var row in rows)
        {
            using var doc = JsonDocument.Parse(row.Fields);
            if (doc.RootElement.TryGetProperty(markerField, out _))
            {
                known.Add(row.SubjectId);
            }
        }

        return known;
    }

    // A client can own many instances of the same section (many bookings, many waitlist entries), so
    // existence has to be checked per instance id, not per (subject, section). The id lives inside the
    // already-written Fields JSON -- the same field name the live event writes -- rather than in a
    // dedicated column, because adding one would mean a schema change per section.
    //
    // One query per (tenant, section), not per (tenant, client, section) -- the same shape
    // LoadClientsWithFieldAsync already uses. Grouped by SubjectId here in memory, since the rows for
    // every client in the tenant come back in a single round trip (review, #4629).
    private static async Task<Dictionary<Guid, HashSet<Guid>>> LoadKnownInstanceIdsByClientAsync(
        OutboxDbContext outbox,
        PersonalDataSubjectKind kind,
        FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId,
        string section,
        string idField,
        CancellationToken cancellationToken)
    {
        var rows = await outbox.PersonalDataRecords
            .Where(r => r.SubjectKind == kind && r.SubjectTenantId == tenantId && r.Section == section)
            .Select(r => new { r.SubjectId, r.Fields })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byClient = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var row in rows)
        {
            using var doc = JsonDocument.Parse(row.Fields);
            if (!doc.RootElement.TryGetProperty(idField, out var element)
                || !Guid.TryParse(element.GetString(), out var id))
            {
                continue;
            }

            if (!byClient.TryGetValue(row.SubjectId, out var ids))
            {
                ids = [];
                byClient[row.SubjectId] = ids;
            }

            ids.Add(id);
        }

        return byClient;
    }

    // The Actor-subject twin of LoadKnownInstanceIdsByClientAsync: an actor has no tenant, so the rows are found by
    // kind and section alone. A booking id is globally unique, so a venue-less row and a rented-hall row never collide.
    private static async Task<Dictionary<Guid, HashSet<Guid>>> LoadKnownActorInstanceIdsAsync(
        OutboxDbContext outbox, string section, string idField, CancellationToken cancellationToken)
    {
        var rows = await outbox.PersonalDataRecords
            .Where(r => r.SubjectKind == PersonalDataSubjectKind.Actor && r.Section == section)
            .Select(r => new { r.SubjectId, r.Fields })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byActor = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var row in rows)
        {
            using var doc = JsonDocument.Parse(row.Fields);
            if (!doc.RootElement.TryGetProperty(idField, out var element)
                || !Guid.TryParse(element.GetString(), out var id))
            {
                continue;
            }

            if (!byActor.TryGetValue(row.SubjectId, out var ids))
            {
                ids = [];
                byActor[row.SubjectId] = ids;
            }

            ids.Add(id);
        }

        return byActor;
    }

    private readonly record struct ModuleBackfillResult(HashSet<(Guid Tenant, Guid Client)> ActorsTouched, int RowsWritten);
}
