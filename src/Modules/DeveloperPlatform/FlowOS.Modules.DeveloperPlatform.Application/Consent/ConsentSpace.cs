// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Consent;

// Added: what the app does not read here yet; empty for a first consent.
public sealed record ConsentSpace(TenantId TenantId, IReadOnlyList<AppScope> Added);
