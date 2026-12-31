// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

// Never carry the token.
public sealed record SpaceAdsConversionsConnected(TenantId TenantId, string DatasetId, int TermsVersion, Guid AcceptedByUserId, DateTimeOffset OccurredAt);

public sealed record SpaceAdsConversionsDisconnected(TenantId TenantId, DateTimeOffset OccurredAt);

public sealed record TeacherAdsConversionsConnected(PlatformActorId ActorId, string DatasetId, int TermsVersion, DateTimeOffset OccurredAt);

public sealed record TeacherAdsConversionsDisconnected(PlatformActorId ActorId, DateTimeOffset OccurredAt);
