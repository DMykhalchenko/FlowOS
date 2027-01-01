// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>Who a visitor's permission is for: the owner of the class or of the membership, a space or a teacher (DEC-456, rule 1).</summary>
public abstract record AdsRecipient
{
    private AdsRecipient() { }

    public sealed record Space(TenantId TenantId) : AdsRecipient;

    public sealed record Teacher(PlatformActorId ActorId) : AdsRecipient;
}
