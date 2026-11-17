// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>
/// The narrow «act as the space» of DEC-416: may <paramref name="actor"/> write as <paramref name="space"/> to <paramref name="recipient"/>
/// about the class <paramref name="classId"/>? True only for the leader of THAT class of the space and only for a person confirmed-booked on it.
/// Conversations does not know classes or bookings, so the answer is Web's to give (the same composition as the class broadcast itself).
/// It grants nothing else: not a space's other conversations, not reading, not another class.
/// </summary>
public interface IClassBroadcastAuthority
{
    Task<bool> MayBroadcastAsync(PlatformActorId actor, TenantId space, Guid classId, PlatformActorId recipient, CancellationToken cancellationToken);
}
