// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

/// <summary>
/// What a date belongs to (#12147 layer 15): its series, or itself when it has none, and when that offer was FIRST opened for booking
/// (null when none of its dates records it). <paramref name="Weekly"/>: its series keeps a weekly rhythm (<see cref="SeriesCadence"/>), never true for a single class.
/// <paramref name="Confidential"/>: the date itself is a confidential class.
/// </summary>
public sealed record SlotOffer(Guid SlotId, Guid Offer, DateTimeOffset? FirstOpenedAtUtc, bool Weekly = false, bool Confidential = false);

public interface ISlotOfferReader
{
    Task<IReadOnlyList<SlotOffer>> GetAsync(IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken);
}
