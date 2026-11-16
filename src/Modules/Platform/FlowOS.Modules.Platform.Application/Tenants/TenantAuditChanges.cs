// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

// DEC-306 — the «було → стало» of a studio's status change, one state word each side.
internal static class TenantAuditChanges
{
    public static IReadOnlyList<OperatorAuditFieldChange> Status(TenantStatus before, TenantStatus after) =>
        [new(OperatorAuditFields.TenantStatus, before.ToString(), after.ToString())];
}
