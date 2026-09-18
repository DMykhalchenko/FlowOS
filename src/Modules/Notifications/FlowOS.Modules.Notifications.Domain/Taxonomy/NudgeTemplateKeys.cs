// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #2876 — the first-run "next step" nudge template keys, one per (role, step). Delivered in-app only (on the
// Messenger channel, which has no external dispatcher, so the record simply lives in the notification
// centre) and classified Operational/Low in NotificationTaxonomy — so a nudge defers under quiet hours,
// batches into a digest, and is opt-outable in the preference centre, never a Transactional always-on
// receipt. The keys are the single source of truth shared by the classification catalog (here in Domain)
// and the Web trigger/label/deep-link maps, so the three cannot drift onto different strings. Named by
// AppFacet (student/teacher/host) to mirror the facet that requests each set.
public static class NudgeTemplateKeys
{
    public const string StudentCompleteProfile = "nudge.student.complete_profile";
    public const string StudentFindClass = "nudge.student.find_class";
    // DEC-133 (#5894) — requested after a booking by an account with no email (a phone-keyed account books
    // without one), not on first run: it is the one nudge with a trigger other than a facet's first screen.
    public const string StudentAddEmail = "nudge.student.add_email";
    public const string TeacherSetDisciplines = "nudge.teacher.set_disciplines";
    public const string TeacherCreateClass = "nudge.teacher.create_class";
    public const string HostCreateClass = "nudge.host.create_class";
    public const string HostInviteClients = "nudge.host.invite_clients";

    public static readonly IReadOnlyList<string> All =
    [
        StudentCompleteProfile,
        StudentFindClass,
        StudentAddEmail,
        TeacherSetDisciplines,
        TeacherCreateClass,
        HostCreateClass,
        HostInviteClients,
    ];

    public static bool IsNudge(string templateKey) => All.Contains(templateKey);
}
