// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// «Шукають зал» at the host (D52-X63b, #12320 layer 3): the open requests of teachers that fit this space's halls for rent — the same city, a hall with
// room for the people, and a price the teacher's ceiling reaches — each with the teacher's name and the link of their public profile.
public sealed record SpaceHallSeekRow(
    Guid RequestId,
    string TeacherName,
    string ProfileSlug,
    HallSeekWhen When,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline,
    IReadOnlyList<SpaceHallSeekHall> Halls,
    DateOnly FirstDate,
    bool Declined = false,
    bool LeadsHere = false);

// A request this space offered a hall to and the teacher fulfilled elsewhere: the name short, the offer's days and time (D52-X63t, board HallsSeekClosed).
public sealed record SpaceHallSeekClosed(string TeacherName, HallSeekDays Days, TimeOnly Start);

// One hall of the space the request fits, with what its rent would be at each start the host may offer (the dearest of the asked days, per occurrence).
// A start whose price passes the teacher's ceiling is the only one quoted; FlatKopecks is the same window at the hall's plain hour price, so a dearer quote reads as a tariff.
public sealed record SpaceHallSeekHall(Guid HallId, string Name, int Capacity, bool Offered, IReadOnlyDictionary<TimeOnly, long> QuotedKopecks, long FlatKopecks = 0);

// What the host chose in «Запропонувати зал»: a hall, the start (one of the row's options), once or every week, and the last day of a weekly series.
public sealed record SpaceHallSeekOfferChoice(Guid RequestId, Guid HallId, TimeOnly Start, bool Weekly, DateOnly? Until);

public interface ISpaceHallSeekClient
{
    // The tenant is the signed-in host's, passed by the caller from the session. A space that has no city the catalogue knows, or no hall for rent, sees none.
    Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<IReadOnlyList<SpaceHallSeekClosed>> ListClosedAsync(TenantId tenant, CancellationToken cancellationToken);

    // «Запропонувати зал»: refusals come as the domain's own error codes (InvalidOperationException).
    Task OfferAsync(TenantId tenant, SpaceHallSeekOfferChoice choice, CancellationToken cancellationToken);
}
