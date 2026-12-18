// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #13155 (D52-X104) — what a class does when few are booked: one of three, never two. Nothing is the default.
public enum LowAttendanceMode
{
    Nothing = 0,
    Remind = 1,
    Cancel = 2,
}
