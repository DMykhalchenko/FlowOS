// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

// The closed v1 permission list (authorization-model.md → Scope taxonomy). Persisted by name; no payment scope exists.
public enum AppScope
{
    SchedulingRead = 0,
    BookingRead = 1,
    MembershipRead = 2,
    AttendanceRead = 3,
    ClientReadBasic = 4,
    ClientReadFull = 5,
    ShopRead = 6,
    LeasingRead = 7,
}
