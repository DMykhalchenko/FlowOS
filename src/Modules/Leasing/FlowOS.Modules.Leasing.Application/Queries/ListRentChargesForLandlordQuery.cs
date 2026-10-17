// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Оплати → Оренда» (D18-H4..H6, DEC-235 item 7): the landlord's rent charges with the two figures the screen leads with. The rows are
// the landlord's own, by TenantId; payer NAMES are not in Leasing (a payer is an opaque subject) and the Web layer composes them.
//
// `Month` filters the rows by the moment each one is ABOUT: a Settled charge by when it was settled, a Waived by when it was waived, a
// Cancelled by when it was cancelled, a Due one by when it was recorded — so the list for a month and the «отримано за місяць» figure
// agree about what happened in it. «Чекає» is NOT a month figure: it is every Due charge, whenever it arose, which is what the host still
// has to chase. A screen that wants the «Потребує дії» block asks for `Status = Due` with no month.
//
// The month is read in the STUDIO's zone, not UTC: a payment settled at 23:30 on the 31st in Kyiv belongs to that month, whatever UTC says.
public sealed record ListRentChargesForLandlordQuery(
    TenantId LandlordTenantId,
    RentChargeStatus? Status = null,
    int? Year = null,
    int? Month = null,
    string? StudioTimeZoneId = null,
    int Skip = 0,
    int Take = ListRentChargesForLandlordQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;
}

public sealed record RentChargeRowDto(
    RentChargeId Id,
    RentPayer Payer,
    string OccurrenceRef,
    long AmountKopecks,
    RentChargeStatus Status,
    DateTimeOffset RecordedAt,
    // The moment this row is about (the filter's moment): settled / waived / cancelled at, or recorded at for a Due one.
    DateTimeOffset AboutAt,
    // A Due charge that stayed Due after a late cancellation is told apart from a plain Due one by this (D18-LC); the status did not change.
    DateTimeOffset? LateCancelledAt,
    string? LateCancellationReasonCode,
    string? TerminalReasonCode)
{
    public bool IsLateCancelled => LateCancelledAt is not null;
}

public sealed record RentChargeListPage(
    IReadOnlyList<RentChargeRowDto> Rows,
    int TotalRows,
    // «Чекає»: the sum of EVERY Due charge of the landlord, not only the page and not only the month.
    long DueTotalKopecks,
    // «Отримано» for the month asked, by SettledAt in the studio's zone; zero when no month was asked.
    long SettledInMonthKopecks);
