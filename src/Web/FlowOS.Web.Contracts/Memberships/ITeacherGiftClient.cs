// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>#12603 (D52-X88) — the buyer's side of a gift of a teacher's plan: what can be given, ordering it, and reading one's own order. The money goes to the teacher directly, so
/// nothing here opens a payment.</summary>
public interface ITeacherGiftClient
{
    /// <summary>The teacher's plans sold as a gift; empty while <c>Release.Memberships.TeacherGift</c> is off.</summary>
    Task<IReadOnlyList<TeacherMembershipPlanDto>> GetGiftablePlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    /// <param name="order">The order as the caller named it before sending (#14051): sent again after a lost answer, it is the order already placed.</param>
    Task<TeacherGiftOrderDto> OrderAsync(
        PlatformActorId teacherId, Guid planId, PlatformActorId buyer, string? recipientName, string? wish, CancellationToken cancellationToken, Guid? order = null);

    /// <summary>The buyer's own order, or null. Read whatever the flag says: what was ordered stays readable.</summary>
    Task<TeacherGiftOrderDto?> GetOrderAsync(Guid orderId, PlatformActorId buyer, CancellationToken cancellationToken);
}
