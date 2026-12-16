// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Web.Components.Pages.DeveloperPlatform;

// The rights a version may ask for, in the order of the board DevVersion. The shop and the leasing rights have no words on a board, so they are not offered.
internal static class DeveloperScopes
{
    public static readonly IReadOnlyList<AppScope> Offered =
    [
        AppScope.SchedulingRead, AppScope.BookingRead, AppScope.AttendanceRead, AppScope.MembershipRead,
        AppScope.ClientReadBasic, AppScope.ClientReadFull,
    ];
}
