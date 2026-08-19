// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientCreated(
    TenantId TenantId,
    ClientId ClientId,
    string FirstName,
    string LastName,
    string Email,
    DateTimeOffset OccurredAtUtc);
