// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Places;

public sealed record DisciplinesWelcomedUpdated(
    TenantId TenantId,
    IReadOnlyList<string> DisciplinesWelcomed,
    string Actor,
    DateTimeOffset OccurredAt);
