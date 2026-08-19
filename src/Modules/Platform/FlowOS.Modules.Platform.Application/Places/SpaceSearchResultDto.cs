// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Places;

public sealed record SpaceSearchResultDto(
    Guid TenantId,
    string TenantName,
    string TenantSlug,
    IReadOnlyList<string> DisciplinesWelcomed);
