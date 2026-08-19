// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Events;

public sealed record ExternalCredentialStored(
    ExternalAccountId AccountId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset OccurredAt);

public sealed record ExternalCredentialRotated(
    ExternalAccountId AccountId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    int NewVersion,
    DateTimeOffset OccurredAt);

public sealed record ExternalCredentialRevoked(
    ExternalAccountId AccountId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset RevokedAt);
