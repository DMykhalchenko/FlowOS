// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// How a space is used (DEC-229 item 1, D16-M2): rented out by the hour, run on its own schedule, or both.
// Unlike PremisesKind this one drives behaviour — it decides which hours are offered for rent and which
// accent the public page takes (D19-S7). Persisted by ordinal, so a new mode goes at the END.
public enum OperatingMode
{
    Rental = 0,
    OwnSchedule = 1,
    Both = 2,
}
