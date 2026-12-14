// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

public sealed record ApiCaller(TenantId TenantId, AppRegistrationId AppId, AppInstallationId InstallationId, IReadOnlyList<AppScope> Scopes);
