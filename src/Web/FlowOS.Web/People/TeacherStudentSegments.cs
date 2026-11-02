// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.CRM;

namespace FlowOS.Web.People;

// «Мої учні» (board MyStudents, D27-T1, #8762): the segments of the teacher's own list, the same three as a studio's «Учні» and counted by the same constant (D27-K5).
// The teacher lens knows the start of the relationship and the last act, which for a person who attends is the first and the last visit; a person with no act belongs to none.
public static class TeacherStudentSegments
{
    public static ClientSegment? Of(PersonRowDto row, DateTimeOffset now) =>
        row is { ActCount: > 0, Since: { } since, LastActAt: { } last }
            ? ClientSegments.Of(new ClientVisitSummary(since, last, row.ActCount), now)
            : null;

    // #9279: a person the teacher can neither name nor reach is not a student in their list — there is nothing to show on the row and nothing to do with it. A name from the person's own profile,
    // or a contact they opened to this teacher, is enough; a studio's client who came to the studio's class stays in the studio's list, not here.
    public static bool IsKnown(PersonRowDto row) => row.ContactShared || !string.IsNullOrWhiteSpace(row.DisplayName);

    // #9279 (owner 02.11): «Прибрати зі списку» hides the person from the teacher's own list — the history stays, the row goes.
    public static bool IsListed(PersonRowDto row) => !row.IsHidden && IsKnown(row);

    // Pressing a numeral narrows to its segment; «all» is the whole list.
    public static IReadOnlyList<PersonRowDto> Narrow(IReadOnlyList<PersonRowDto> rows, string view, DateTimeOffset now) =>
        view switch
        {
            Walking => [.. rows.Where(r => Of(r, now) == ClientSegment.Walking)],
            New => [.. rows.Where(r => Of(r, now) == ClientSegment.New)],
            Gone => [.. rows.Where(r => Of(r, now) == ClientSegment.Gone)],
            _ => rows,
        };

    public const string All = "all";
    public const string Walking = "walking";
    public const string New = "new";
    public const string Gone = "gone";
}
