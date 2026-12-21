// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Components;

// #8497 — /account/activate-teacher lands on the feed with the new page address in `teacher_welcome`. The
// shell reads it twice (the «Меню» comes up, a toast offers the page), so the parsing lives here once.
public static class TeacherWelcome
{
    public const string QueryKey = "teacher_welcome";

    public static string? SlugFrom(NavigationManager nav)
    {
        var query = QueryHelpers.ParseQuery(new Uri(nav.Uri).Query);
        return query.TryGetValue(QueryKey, out var value) && PractitionerSlug.TryFrom(value.ToString(), out var slug)
            ? slug.Value
            : null;
    }
}
