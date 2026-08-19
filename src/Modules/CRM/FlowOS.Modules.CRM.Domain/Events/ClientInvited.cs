// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientInvited(
    TenantId TenantId,
    ClientId ClientId,
    ClientInvitationId InvitationId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset OccurredAtUtc);
