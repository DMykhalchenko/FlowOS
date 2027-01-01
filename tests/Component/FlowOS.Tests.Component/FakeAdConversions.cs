// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

internal sealed class FakeAdConversions : IAdConversions
{
    public List<(Guid SlotId, Guid BookingId)> Booked { get; } = [];
    public List<(TenantId Space, Guid PurchaseId)> Requested { get; } = [];
    public List<(PlatformActorId Teacher, Guid OrderId)> Ordered { get; } = [];

    public Task BookedAsync(Guid slotId, Guid bookingId)
    {
        Booked.Add((slotId, bookingId));
        return Task.CompletedTask;
    }

    public Task MembershipRequestedAsync(TenantId space, Guid purchaseId)
    {
        Requested.Add((space, purchaseId));
        return Task.CompletedTask;
    }

    public Task TeacherGiftOrderedAsync(PlatformActorId teacher, Guid orderId)
    {
        Ordered.Add((teacher, orderId));
        return Task.CompletedTask;
    }
}
