// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Web.DeveloperPlatform;

public sealed record ConsentViewSpace(Guid TenantId, string Name, IReadOnlyList<AppScope> Added);
