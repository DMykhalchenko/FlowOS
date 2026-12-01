using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>
/// The stand-catalogue state an article is walked or recorded on (FlowOS#11048, D9 and D11): its own <c>state:</c>, else the default of its role. One place, so the capture of the pictures and the recording of the clips cannot
/// take different data for the same article. FLOWOS_HELP_HOST_STATE / FLOWOS_HELP_STUDENT_STATE name another default.
/// </summary>
public static class HelpArticleStates
{
    public static string StateOf(HelpArticle article) =>
        article.State
        ?? (article.Role == HelpRole.Learning
            ? Environment.GetEnvironmentVariable("FLOWOS_HELP_STUDENT_STATE") ?? "student-payments"
            : Environment.GetEnvironmentVariable("FLOWOS_HELP_HOST_STATE") ?? "host-first-day");
}
