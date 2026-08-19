// SPDX-License-Identifier: Apache-2.0
using System.Net.Mail;
using FlowOS.Modules.Notifications.Infrastructure.Email;

namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// Whether this letter can be answered, and where the answer lands (#4142).
/// </summary>
/// <remarks>
/// <para>ONE method, read by both halves of the same fact: the dispatch worker sets the header from it and
/// the composer chooses the postscript copy from it. Two reads of one condition in two places is how the
/// footer's opt-out link and its reason line came apart in #4124 — and the failure here is worse, because
/// the halves that disagree are a sentence telling a refused person to answer this message and a message
/// whose only address is `no-reply@`.</para>
///
/// <para>ВІДМОВА and nothing else. Every other mood's next step is either self-service or nothing, and a
/// Reply-To on all of them would turn a mailbox staffed for refusals into the destination for every
/// «дякую» in the catalogue.</para>
/// </remarks>
internal static class EmailLetterReplyTo
{
    internal static string? For(string templateKey, EmailOptions options)
    {
        if (!IsDeliverable(options))
            return null;

        return EmailLetterMoodMap.TryResolveMood(templateKey, out var mood) && mood is EmailLetterMood.Refusal
            ? options.ReplyToAddress!.Trim()
            : null;
    }

    /// <summary>
    /// A configured value that is not an address — `support`, a comma-separated pair — answers false, so the
    /// letter degrades to the postscript that asks nothing of the reader.
    /// </summary>
    /// <remarks>
    /// <para>The alternative is worse than the gap this closes. `SmtpEmailSender` treats a malformed Reply-To as a
    /// permanent failure, and the dispatch worker marks a permanent failure `WillRetry: false` — so one typo
    /// in `Email__ReplyToAddress` would mean a person whose privacy request was DECLINED never receives the
    /// letter at all, and correcting the config later does not bring the dropped rows back. Before the header
    /// existed that misconfiguration could not happen; a feature that adds a way to lose mail entirely has
    /// not improved the letter. The typo is surfaced by a log line instead (<see cref="IsMisconfigured"/>).</para>
    ///
    /// <para>The separator check is NOT redundant with `MailAddress.TryCreate`, and finding that out cost a
    /// red CI: `a@b.c, d@e.f` is REJECTED by the parser on this dev host and ACCEPTED on the build node —
    /// same input, same code, two runtimes, opposite answers, so the test asserting the framework's verdict
    /// passed locally and failed in CI. One address is what this option means; saying so here makes the
    /// answer OURS and identical everywhere, instead of inheriting whichever tolerance the host's
    /// `System.Net.Mail` happens to have.</para>
    /// </remarks>
    private static bool IsDeliverable(EmailOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ReplyToAddress))
            return false;

        var candidate = options.ReplyToAddress.Trim();

        return !candidate.Contains(',', StringComparison.Ordinal)
            && !candidate.Contains(';', StringComparison.Ordinal)
            && MailAddress.TryCreate(candidate, out _);
    }

    /// <summary>Configured, and not an address — the one state worth saying out loud.</summary>
    internal static bool IsMisconfigured(EmailOptions options) =>
        !string.IsNullOrWhiteSpace(options.ReplyToAddress) && !IsDeliverable(options);
}
