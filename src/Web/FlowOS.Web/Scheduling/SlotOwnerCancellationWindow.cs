// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// #7475 (DEC-274 item 3, DEC-094) — whose cancellation window a slot uses. The owner's, never the venue's:
// a practitioner's own setting for a studio-less slot and for a hall they rent, the studio's for its own slot.
// A null means the owner has no stored value; each falls back to its own default.
public static class SlotOwnerCancellationWindow
{
    public static TimeSpan Resolve(SlotOwnerKind ownerKind, int? practitionerHours, int? studioHours) =>
        TimeSpan.FromHours(ownerKind switch
        {
            SlotOwnerKind.Practitioner => practitionerHours ?? PractitionerProfile.DefaultCancellationWindowHours,
            _ => studioHours ?? Tenant.DefaultCancellationWindowHours,
        });
}
