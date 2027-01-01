// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Web.Memberships;

/// <summary>#14051 — a teacher's plan as a gift by the address of the teacher, in one read: for the page of the site and the screen of the app.</summary>
public interface ITeacherGiftOfferClient
{
    /// <summary>Null when there is no such public teacher, or nothing to show: the plan is not sold as a gift and the viewer has no such order of it.</summary>
    /// <param name="order">The order the viewer placed before; one of anybody else, or of another plan, is not told.</param>
    Task<TeacherGiftOffer?> GetAsync(string teacher, Guid planId, PlatformActorId? viewer, Guid? order, CancellationToken cancellationToken);

    /// <summary>
    /// Orders the plan. The caller names the order before sending it, so the same one sent again after a lost answer is the order already placed. Null when there is no such public teacher.
    /// Throws the domain's own code when the plan is not sold as a gift or the words are refused.
    /// </summary>
    Task<TeacherGiftOrderDto?> OrderAsync(string teacher, Guid planId, PlatformActorId buyer, Guid order, string? recipientName, string? wish, CancellationToken cancellationToken);
}

/// <param name="Plan">The plan while it is sold as a gift.</param>
/// <param name="Order">The viewer's own order, where it stands now.</param>
public sealed record TeacherGiftOffer(Guid TeacherId, string TeacherName, TeacherMembershipPlanDto? Plan, TeacherGiftOrderDto? Order);
