// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #4642 — DEC-096's whole of v1: recorded and VISIBLE to the two parties. Read-side names come from the
// Web composition root (Leasing itself never learns a display name — RentPayer stays an opaque subject
// VO, per the module's own discipline), same shape CollaborationClient already uses for TenantName.
public interface IRentChargeClient
{
    // The LANDLORD's receivables in the given window — one row per rented occurrence this studio is owed
    // for. Windowed HERE (not by the caller after the fact): the repository carries no window of its own,
    // and resolving a payer name for every row in the landlord's whole history before throwing most of
    // them away is real, avoidable work every time the feed cell loads (#4642 review).
    Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(
        TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // The PRACTITIONER's own obligations, across every venue they lease from (deliberately cross-tenant).
    Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #6315 — what one lease has been used for, as the lease sheet's «use» block reads it: one charge per
    // class created under the grant (DEC-094 rule 5), so the charges ARE the use. Summed here rather than
    // returned as rows because the sheet shows totals, and a row list would resolve nothing it renders.
    Task<RentUseSummary> GetUseForLeaseAsync(TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken);

    // Only the landlord may settle (DEC-096) — the caller supplies the tenant it believes owns the row,
    // and SettleRentChargeHandler's own tenant-scoped lookup is the real enforcement.
    // #7354 (D18-H4..H6) — «Оплати → Оренда»: the month asked in the studio's zone, with the two figures the screen leads with. Due is every charge still to collect
    // (any month), Month the rows that happened in the month (ListRentChargesForLandlordQuery's own filter), so «Потребує дії» and the history do not depend on each other.
    Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken);

    Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken);

    // #10828 (layer 4e, boards RentChargeDetail / DeskRentChargeDetail) — what the detail sheet shows under the amount: the hall, the window and the hourly rate of the
    // rental the charge was recorded for. Null when the charge is not a hall rental (its occurrence is a class) or the rental is gone. A default member, so a double that
    // never reads facts needs no change.
    Task<RentChargeFacts?> GetFactsAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken) => Task.FromResult<RentChargeFacts?>(null);
}

// Each operation resolves its handlers/repository from a fresh DI child scope rather than
// constructor-injecting them, so an overlapping call from the feed and its detail sheet never race on
// the one circuit-scoped DbContext (ADR-0014, the #2453 hazard).
public sealed class RentChargeClient : IRentChargeClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RentChargeClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(
        TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var all = await charges.ListForLandlordAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);

        // Filtered to the window BEFORE resolving any name — a landlord's history can span far more
        // occurrences than one load's window, and a name resolved for a row about to be discarded is
        // wasted work repeated on every load.
        var rows = all.Where(r => r.RecordedAt >= from && r.RecordedAt <= to).ToList();
        if (rows.Count == 0) return [];

        // Only a Practitioner payer needs a name resolved (a Studio payer's own tenant is never this
        // landlord — RentCharge.Record refuses that row, DEC-096 IsCoherentWith). A dedicated
        // display-name-only query, not GetOwnProfileAsync: that query is named and shaped for a
        // practitioner reading THEIR OWN full profile (bio, gallery, disciplines, location) — reusing it
        // here for a landlord resolving a THIRD PARTY's identity would both over-fetch and read past a
        // caller who has no business seeing those fields (#4642 review).
        var names = scope.ServiceProvider.GetRequiredService<GetPractitionerDisplayNameHandler>();
        var resolved = new Dictionary<Guid, string>();
        foreach (var actorId in rows.Where(r => r.Payer.Kind == RentPayerKind.Practitioner).Select(r => r.Payer.Id).Distinct())
        {
            var name = await names.HandleAsync(new GetPractitionerDisplayNameQuery(new PlatformActorId(actorId)), cancellationToken)
                .ConfigureAwait(false);
            resolved[actorId] = name ?? string.Empty;
        }

        // #5698 — the same Practitioner-only set as the name resolve above; a Studio payer has no face.
        var faces = await scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync(
                [.. rows.Where(r => r.Payer.Kind == RentPayerKind.Practitioner).Select(r => new PlatformActorId(r.Payer.Id)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(r => ToDto(
                r, resolved.GetValueOrDefault(r.Payer.Id), landlordName: string.Empty,
                faces.GetValueOrDefault(r.Payer.Id)))
            .ToList();
    }

    public async Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var studioTime = services.GetRequiredService<StudioTime>();
        var now = studioTime.ToDisplay(services.GetRequiredService<TimeProvider>().GetUtcNow());
        var handler = services.GetRequiredService<ListRentChargesForLandlordHandler>();

        var due = await handler.HandleAsync(
            new ListRentChargesForLandlordQuery(landlordTenantId, RentChargeStatus.Due, Take: ListRentChargesForLandlordQuery.MaxPageSize), cancellationToken).ConfigureAwait(false);
        var month = await handler.HandleAsync(
            new ListRentChargesForLandlordQuery(landlordTenantId, Year: now.Year, Month: now.Month, StudioTimeZoneId: studioTime.Id, Take: ListRentChargesForLandlordQuery.MaxPageSize), cancellationToken).ConfigureAwait(false);

        var all = due.Rows.Concat(month.Rows).ToList();
        var names = services.GetRequiredService<GetPractitionerDisplayNameHandler>();
        var resolved = new Dictionary<Guid, string>();
        foreach (var actorId in all.Where(r => r.Payer.Kind == RentPayerKind.Practitioner).Select(r => r.Payer.Id).Distinct())
            resolved[actorId] = await names.HandleAsync(new GetPractitionerDisplayNameQuery(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false) ?? string.Empty;

        RentChargeDto Of(RentChargeRowDto r) => new(
            r.Id.Value, landlordTenantId.Value, string.Empty, r.Payer.Kind.ToString(), r.Payer.Id, resolved.GetValueOrDefault(r.Payer.Id) ?? string.Empty,
            r.OccurrenceRef, r.AmountKopecks, r.Status.ToString(), r.RecordedAt,
            r.Status == RentChargeStatus.Settled ? r.AboutAt : null,
            r.Status == RentChargeStatus.Waived ? r.AboutAt : null,
            r.Status == RentChargeStatus.Cancelled ? r.AboutAt : null,
            r.TerminalReasonCode, null, r.LateCancelledAt);

        return new RentLedgerDto(
            [.. due.Rows.Select(Of)],
            [.. month.Rows.Where(r => r.Status != RentChargeStatus.Due).Select(Of)],
            due.DueTotalKopecks, month.SettledInMonthKopecks, now.Year, now.Month);
    }

    public async Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var rows = await charges.ListForPayerAsync(RentPayer.Practitioner(actorId), cancellationToken).ConfigureAwait(false);

        if (rows.Count == 0) return [];

        // Batch-resolves each distinct landlord's name once, mirroring CollaborationClient.GetOwnCollaborationsAsync.
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var landlordNames = new Dictionary<Guid, string>();
        foreach (var tenantId in rows.Select(r => r.TenantId.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            landlordNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        return rows.Select(r => ToDto(r, payerName: string.Empty, landlordNames.GetValueOrDefault(r.TenantId.Value))).ToList();
    }

    public async Task<RentUseSummary> GetUseForLeaseAsync(
        TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var charges = await scope.ServiceProvider.GetRequiredService<IRentChargeRepository>()
            .ListForLeaseAsync(landlordTenantId, leaseId, cancellationToken)
            .ConfigureAwait(false);

        return RentUseSummary.Of(charges.Select(c => (c.Status, c.AmountKopecks)));
    }

    public async Task<RentChargeFacts?> GetFactsAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken)
    {
        const string prefix = "rental-";
        if (!occurrenceRef.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParse(occurrenceRef.AsSpan(prefix.Length), out var requestGuid)
            || !string.Equals(RentCharge.RentalOccurrenceRef(requestGuid), occurrenceRef, StringComparison.Ordinal))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var request = await scope.ServiceProvider.GetRequiredService<IHallRentalRequestRepository>()
            .FindAsync(landlordTenantId, HallRentalRequestId.From(requestGuid), cancellationToken).ConfigureAwait(false);
        if (request is null)
            return null;

        var hall = await scope.ServiceProvider.GetRequiredService<IHallRepository>()
            .FindAsync(new HallId(request.HallId), landlordTenantId, cancellationToken).ConfigureAwait(false);

        var seconds = (request.WindowEndUtc - request.WindowStartUtc).TotalSeconds;
        long? perHour = request.PriceKopecks is { } price && seconds > 0
            ? (long)Math.Round(price * 3600d / seconds, MidpointRounding.AwayFromZero)
            : null;

        return new RentChargeFacts(hall?.Name ?? string.Empty, request.WindowStartUtc, request.WindowEndUtc, perHour);
    }

    public async Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SettleRentChargeHandler>();
        await handler.HandleAsync(new SettleRentChargeCommand(landlordTenantId, id), cancellationToken).ConfigureAwait(false);

        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var charge = await charges.FindAsync(landlordTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("rent_charge.not_found");
        return ToDto(charge, payerName: string.Empty, landlordName: string.Empty);
    }

    public async Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WaiveRentChargeHandler>();
        await handler.HandleAsync(new WaiveRentChargeCommand(landlordTenantId, id, reasonCode), cancellationToken).ConfigureAwait(false);

        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var charge = await charges.FindAsync(landlordTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("rent_charge.not_found");
        return ToDto(charge, payerName: string.Empty, landlordName: string.Empty);
    }

    private static RentChargeDto ToDto(RentCharge charge, string? payerName, string? landlordName, string? payerFaceRef = null) => new(
        charge.Id.Value,
        charge.TenantId.Value,
        landlordName ?? string.Empty,
        charge.Payer.Kind.ToString(),
        charge.Payer.Id,
        payerName ?? string.Empty,
        charge.OccurrenceRef,
        charge.AmountKopecks,
        charge.Status.ToString(),
        charge.RecordedAt,
        charge.SettledAt,
        charge.WaivedAt,
        charge.CancelledAt,
        charge.TerminalReasonCode,
        payerFaceRef);
}

// #10828 — the facts of the hall rental behind a charge. HallName is empty when the hall no longer exists; RatePerHourKopecks is null when the rental was never priced.
public sealed record RentChargeFacts(string HallName, DateTimeOffset StartUtc, DateTimeOffset EndUtc, long? RatePerHourKopecks);

// The Web-layer read/write shape of a RentCharge. PayerDisplayName/LandlordName are populated by
// whichever side asked (the landlord already knows its own name; the payer already knows theirs) —
// never both, so a caller does not read a name nobody resolved as if it were real.
public sealed record RentChargeDto(
    Guid Id,
    Guid LandlordTenantId,
    string LandlordName,
    string PayerKind,
    Guid PayerId,
    string PayerDisplayName,
    string OccurrenceRef,
    long AmountKopecks,
    string Status,
    DateTimeOffset RecordedAt,
    DateTimeOffset? SettledAt,
    DateTimeOffset? WaivedAt,
    DateTimeOffset? CancelledAt,
    string? TerminalReasonCode,
    // #5698 — the payer's face, resolved only for a Practitioner payer (PayerId is their platform actor
    // directly for that kind; a Studio payer is a tenant and has none). Populated only by
    // GetForLandlordAsync, the read PaymentsFeedSource actually renders.
    string? PayerFaceRef = null,
    // #7354 (D18-LC) — when a Due charge stayed Due after a cancellation too late to be free; the history says «пізнє скасування» for it. Only the ledger read sets it.
    DateTimeOffset? LateCancelledAt = null)
{
    public bool IsLateCancelled => LateCancelledAt is not null;
}

// #7354 — what «Оплати → Оренда» draws: the two lists and the two figures («Чекає», «<місяць>, отримано»); Year/Month name the month in the studio's zone.
public sealed record RentLedgerDto(
    IReadOnlyList<RentChargeDto> Due,
    IReadOnlyList<RentChargeDto> Month,
    long DueTotalKopecks,
    long SettledInMonthKopecks,
    int Year,
    int MonthNumber);

