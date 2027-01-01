// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Integrations;

/// <summary>What a public page tells after its visitor booked or asked to buy (#13976). Never throws and never changes what the page does next.</summary>
public interface IAdConversions
{
    Task BookedAsync(Guid slotId, Guid bookingId);

    Task MembershipRequestedAsync(TenantId space, Guid purchaseId);

    Task TeacherGiftOrderedAsync(PlatformActorId teacher, Guid orderId);
}
