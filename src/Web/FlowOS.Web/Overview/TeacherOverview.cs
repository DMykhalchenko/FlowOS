// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Overview;

// A sum of money with the same sum of the previous period; Previous is null when it could not be read.
public sealed record OverviewMoney(long Kopecks, long? Previous);

// D25-T2, «Де ви ведете»: the attendance of the period in one place, and who the money of its classes belongs to. TenantId is the studio or space, null for «особисто».
public sealed record TeacherPlaceRow(LeaderClassPlace Place, Guid? TenantId, LeaderClassPaidTo PaidTo, int Attendance);

// The read model of the overview of a teacher (DEC-269). The same period and the same numbers as a space's, over every class the teacher leads or owns, whoever organises it; a section that could not be read is null — unknown, never a zero.
public sealed record TeacherOverview(
    OverviewPeriod Period,
    OverviewRange Current,
    OverviewRange Previous,
    OverviewCount? Attendance,
    // Only the classes whose places are the teacher's to read: their own, and those of a space they host. A foreign studio's places are that studio's data (D25-K2).
    OverviewRatio? Fill,
    // D25-T3: only the payments that come to the teacher; a studio's income is not here.
    OverviewMoney? Income,
    // Students whose first visit to a class of the teacher's OWN fell in the period; the same restriction as the fill.
    OverviewNewStudents? NewStudents,
    IReadOnlyList<OverviewWeek>? Weeks,
    IReadOnlyList<TeacherPlaceRow>? Places,
    bool? HasClosedClass);
