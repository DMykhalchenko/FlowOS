// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Identity;

public sealed record SocialIdentityLinked(
    Guid UserId,
    TenantId? TenantId,
    string Provider,
    string ProviderKey,
    DateTimeOffset LinkedAt);

public sealed record UserRegisteredViaSocialProvider(
    Guid UserId,
    TenantId TenantId,
    string Provider,
    string ProviderKey,
    DateTimeOffset RegisteredAt);

public sealed record UserSignedInViaSocialProvider(
    Guid UserId,
    TenantId? TenantId,
    string Provider,
    DateTimeOffset SignedInAt);
