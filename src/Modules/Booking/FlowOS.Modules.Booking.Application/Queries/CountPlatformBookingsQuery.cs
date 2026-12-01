// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>#7553 / D34-O2 — how many bookings were requested platform-wide in [From, To). A count: no booking, person, tenant or
/// slot appears in the answer, the same standing as <see cref="GetFirstTouchBookingCountsQuery"/> whose platform-wide read it reuses.</summary>
public sealed record CountPlatformBookingsQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class CountPlatformBookingsHandler
{
    private readonly IBookingRepository _repository;

    public CountPlatformBookingsHandler(IBookingRepository repository) => _repository = repository;

    // shortcut: reads the two-column attribution rows of the window and counts them, instead of a COUNT(*) on the repository port
    // — a new port method would touch five test fakes; upgrade when a week of bookings no longer fits comfortably in memory.
    public async Task<int> HandleAsync(CountPlatformBookingsQuery query, CancellationToken cancellationToken) =>
        (await _repository.GetAttributionRowsAsync(null, query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false)).Count;
}
