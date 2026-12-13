// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// D52-X69 (#12188; boards EventMoveReceive, EventMoveStudent) — what the PERSON sees of a space's proposal to move their booking, and their answer. The classes' facts belong to Scheduling
// and the host's name to Practitioner, so they are composed here. The proposal belongs to the account it names: for anyone else it reads as absent. The money line is the two LIST prices
// compared (a booking on special terms keeps them through the move, so the figure is what the list prices say, not a promise of the charge).
public sealed record TransferProposalClassView(string Title, DateTimeOffset StartUtc, string? PlaceName);

public enum TransferPriceChange
{
    Same = 0,
    Dearer = 1,
    Cheaper = 2,
}

public sealed record TransferProposalView(
    Guid ProposalId, string HostName, TransferProposalClassView From, TransferProposalClassView To, int SeatsTaken, int Capacity,
    TransferPriceChange PriceChange, long DifferenceKopecks, DateTimeOffset ExpiresAtUtc, string? Message = null);

public interface ITransferProposalClient
{
    Task<TransferProposalView?> GetAsync(PlatformActorId person, Guid proposalId, CancellationToken cancellationToken);
}

// ADR-0014: one child scope per operation — the sheet loads beside the feed on the one circuit.
public sealed class TransferProposalClient : ITransferProposalClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public TransferProposalClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<TransferProposalView?> GetAsync(PlatformActorId person, Guid proposalId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();

        var proposal = await bookings.FindTransferProposalAsync(new BookingId(proposalId), cancellationToken).ConfigureAwait(false);
        if (proposal is not { IsOpenTransferProposal: true } || proposal.TransferAnswerActorId != person.Value
            || proposal.TransferFromBookingId is not { } fromId || proposal.InviteExpiresAtUtc is not { } expires || expires <= _time.GetUtcNow())
        {
            return null;
        }

        var original = (await bookings.GetByIdsAsync([new BookingId(fromId)], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var toSlot = await slots.FindByIdAsync(new ScheduleSlotId(proposal.SlotId.Value), cancellationToken).ConfigureAwait(false);
        var fromSlot = original is null ? null : await slots.FindByIdAsync(new ScheduleSlotId(original.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (toSlot is null || fromSlot is null)
            return null;

        var halls = sp.GetRequiredService<IHallNameLookup>();
        var hallIds = new[] { fromSlot.HallId, toSlot.HallId }.Where(h => h is not null).Select(h => h!.Value.Value).Distinct().ToList();
        var names = hallIds.Count == 0 ? new Dictionary<Guid, string>() : await halls.GetNamesAsync(hallIds, cancellationToken).ConfigureAwait(false);
        string? PlaceOf(HallId? hall) => hall is { } h && names.TryGetValue(h.Value, out var name) ? name : null;

        var host = (await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(new PlatformActorId(proposal.InvitedByActorId!.Value), cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
        var held = await bookings.CountConfirmedForSlotsAsync([proposal.SlotId], cancellationToken).ConfigureAwait(false);

        var difference = (toSlot.PriceKopecks ?? 0) - (fromSlot.PriceKopecks ?? 0);
        return new TransferProposalView(
            proposal.Id.Value, host,
            new TransferProposalClassView(fromSlot.Title, fromSlot.ScheduledRange.StartUtc, PlaceOf(fromSlot.HallId)),
            new TransferProposalClassView(toSlot.Title, toSlot.ScheduledRange.StartUtc, PlaceOf(toSlot.HallId)),
            held.TryGetValue(proposal.SlotId, out var taken) ? taken : 0, toSlot.Capacity ?? 0,
            difference == 0 ? TransferPriceChange.Same : difference > 0 ? TransferPriceChange.Dearer : TransferPriceChange.Cheaper,
            Math.Abs(difference), expires, proposal.TransferMessage);
    }
}
