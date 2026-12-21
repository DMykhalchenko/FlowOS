// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Leasing;

// What the teacher reads of a host's offer (D52-X63b, #12320, board HallOfferSheet): the hall by name, the space and its place, the window on the host's own clock and its price.
public sealed record HallOfferDto(
    Guid OfferId, string HallName, string SpaceName, string? Place, HallSeekDays Days, TimeOnly Start, HallSeekDuration Duration,
    bool Weekly, DateOnly Until, int Seats, long PriceKopecks, IReadOnlyList<string>? Conditions = null);

// «Забронювати» / «Відхилити» of the teacher's side of one offer. ADR-0014: each operation resolves its handlers from a fresh child scope.
public interface IHallSeekOfferClient
{
    // Null when the offer is gone, not for this teacher, or already answered.
    Task<HallOfferDto?> GetAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    // The number of rentals confirmed. All or none: a window of the series that is taken fails the whole booking with a HallSeekWindowTakenException that names its date.
    Task<int> BookAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);
}
