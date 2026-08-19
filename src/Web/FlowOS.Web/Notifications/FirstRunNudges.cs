// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Components;

namespace FlowOS.Web.Notifications;

// #2876 — the role-aware set of first-run "next step" nudges, keyed by the active facet. Each key is
// classified Operational/Low in NotificationTaxonomy, labelled by NotificationLabelResolver, and
// deep-linked by NotificationTarget — so this map only decides WHICH steps a facet is nudged toward, in
// order. Every persona lands on an empty product after first login; these are the one or two actions that
// make it non-empty (student: complete profile → find a class; teacher: set disciplines → create a class;
// host: create a class → invite clients). An unmapped facet gets nothing rather than a wrong nudge.
public static class FirstRunNudges
{
    public static IReadOnlyList<string> ForFacet(AppFacet facet) => facet switch
    {
        AppFacet.Student =>
        [
            NudgeTemplateKeys.StudentCompleteProfile,
            NudgeTemplateKeys.StudentFindClass,
        ],
        AppFacet.Teacher =>
        [
            NudgeTemplateKeys.TeacherSetDisciplines,
            NudgeTemplateKeys.TeacherCreateClass,
        ],
        AppFacet.Host =>
        [
            NudgeTemplateKeys.HostCreateClass,
            NudgeTemplateKeys.HostInviteClients,
        ],
        _ => [],
    };
}
