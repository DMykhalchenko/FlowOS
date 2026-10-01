// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Notifications;

// The tenant a CollaborationRecommended notification is filed under and the recipient refs it is addressed to.
public sealed record CollaborationRecommendationAddressing(TenantId Tenant, IReadOnlyList<string> RecipientRefs);
