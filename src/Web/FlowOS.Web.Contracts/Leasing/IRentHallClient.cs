// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>The window a teacher asks for: a hall, a start (one of the free starts the search returned) and a length in minutes, a multiple of the half-hour step.</summary>
public sealed record HallWindow(Guid LandlordTenantId, Guid HallId, DateTimeOffset StartUtc, int DurationMinutes)
{
    public DateTimeOffset EndUtc => StartUtc.AddMinutes(DurationMinutes);
}

/// <summary>What the rent for a window comes to, priced by the DOMAIN (<see cref="RentalTerms.PriceOf"/>) and not by arithmetic in the page — the evening window and the
/// weekend option are the studio's, and a number the sheet worked out for itself would drift from the one the request is confirmed at.</summary>
public sealed record HallQuote(long PriceKopecks, DateTimeOffset EndUtc);

/// <summary>A request the teacher made. <see cref="Confirmed"/> is true when the studio confirms automatically and the answer came at once; false means Pending for the host.</summary>
public sealed record HallRentalOutcome(Guid RequestId, bool Confirmed);

/// <summary>#7361 slice 3 — the Web seam of the rental sheet. The requester is the signed-in person, passed by the caller from the session and never read from a field.</summary>
public interface IRentHallClient
{
    Task<HallQuote> QuoteAsync(HallWindow window, CancellationToken cancellationToken);

    /// <param name="ownStudios">The studios the requester runs as Host: they dispose of their own halls directly, so a request for one of them is refused.</param>
    Task<HallRentalOutcome> RequestAsync(
        PlatformActorId requester, IReadOnlyCollection<TenantId> ownStudios, HallWindow window, CancellationToken cancellationToken);
}
