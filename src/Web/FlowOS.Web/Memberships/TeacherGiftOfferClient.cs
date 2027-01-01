// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Memberships;

public sealed class TeacherGiftOfferClient(IPractitionerClient practitioners, ITeacherGiftClient gifts) : ITeacherGiftOfferClient
{
    public async Task<TeacherGiftOffer?> GetAsync(string teacher, Guid planId, PlatformActorId? viewer, Guid? order, CancellationToken cancellationToken)
    {
        if (await practitioners.GetPublicProfileBySlugAsync(teacher, cancellationToken).ConfigureAwait(false) is not { } profile)
            return null;

        // What was ordered is read before the offer: a plan taken off sale afterwards takes nothing from the buyer.
        var placed = viewer is { } buyer && order is { } id ? await gifts.GetOrderAsync(id, buyer, cancellationToken).ConfigureAwait(false) : null;
        if (placed is not null && (placed.TeacherId != profile.ActorId || placed.PlanId != planId))
            placed = null;

        var plan = placed is null or { Status: TeacherGiftOrderStatus.Cancelled or TeacherGiftOrderStatus.Lapsed }
            ? (await gifts.GetGiftablePlansAsync(new PlatformActorId(profile.ActorId), cancellationToken).ConfigureAwait(false)).FirstOrDefault(p => p.Id == planId)
            : null;

        return plan is null && placed is null ? null : new TeacherGiftOffer(profile.ActorId, profile.DisplayName, plan, placed);
    }

    public async Task<TeacherGiftOrderDto?> OrderAsync(
        string teacher, Guid planId, PlatformActorId buyer, Guid order, string? recipientName, string? wish, CancellationToken cancellationToken) =>
        await practitioners.GetPublicProfileBySlugAsync(teacher, cancellationToken).ConfigureAwait(false) is { } profile
            ? await gifts.OrderAsync(new PlatformActorId(profile.ActorId), planId, buyer, recipientName, wish, cancellationToken, order).ConfigureAwait(false)
            : null;
}
