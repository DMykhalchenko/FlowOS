// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record TenantAppScopeConsentGranted(
    AppInstallationId InstallationId, TenantId TenantId, AppRegistrationId AppId, int VersionNumber, IReadOnlyList<AppScope> Scopes, PlatformActorId ActorId, DateTimeOffset OccurredAt);
