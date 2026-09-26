// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// The read behind the «Бронювання» feed cell (#2536, #6294): every booking of the given slots, ANY status,
// EITHER subject kind. The cell windows on the class time, so Scheduling chooses the slots — the studio's
// for the Host facet, the ones the teacher owns or leads for the Teacher facet — and this reads their
// bookings. Cross-tenant by design: see IBookingRepository.GetBySlotIdsAsync.
public sealed record GetBookingsForSlotsQuery(IReadOnlyCollection<Guid> SlotIds);

public sealed class GetBookingsForSlotsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetBookingsForSlotsQueryHandler(IBookingRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<SlotBookingDto>> HandleAsync(
        GetBookingsForSlotsQuery query, CancellationToken cancellationToken)
    {
        var bookings = await _repository
            .GetBySlotIdsAsync([.. query.SlotIds.Select(id => new SlotId(id))], cancellationToken)
            .ConfigureAwait(false);

        return bookings.Select(SlotBookingDto.From).ToList();
    }
}
