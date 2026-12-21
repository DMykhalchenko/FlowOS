// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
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
