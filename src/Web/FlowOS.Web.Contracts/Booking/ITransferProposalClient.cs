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
