// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record ApiRefreshTokenReused(
    AppInstallationId InstallationId, TenantId TenantId, AppRegistrationId AppId, Guid FamilyId, DateTimeOffset OccurredAt);
