// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Platform;

// #5976 / DEC-141 §4, §8 — the ONE place the words a locked (or unlocked) person is sent are made. The
// notifier sends what this returns, and the confirmation sheet shows the operator exactly what this returns
// BEFORE they confirm — so the preview is the message rather than a description of it, and the two cannot
// drift.
//
// Always Ukrainian, whatever the operator's culture: the person's language is not known here, and the
// operator's is the wrong guess in a way that matters — a lock message in a language the person cannot read
// is a lock nobody understood.
internal sealed class AccountLockMessageComposer(
    IStringLocalizer<PublicResource> localizer,
    SupportContactResolver supportContact)
{
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk");

    /// <param name="reason">The operator's words — used for a <see cref="AccountLockKind.Violation"/> lock only.
    /// A Compromise lock never reads it: the neutral text carries no detail, by construction.</param>
    public (string Subject, string Body) Locked(AccountLockKind kind, string? reason) =>
        InUkrainian(() => kind == AccountLockKind.Violation && !string.IsNullOrWhiteSpace(reason)
            ? (localizer["Notify.Lock.Subject"].Value,
               localizer["Notify.Lock.Violation.Body", reason, supportContact.Sentence(localizer)].Value)
            : (localizer["Notify.Lock.Subject"].Value,
               localizer["Notify.Lock.Neutral.Body", supportContact.Sentence(localizer)].Value));

    public (string Subject, string Body) Unlocked() =>
        InUkrainian(() => (localizer["Notify.Unlock.Subject"].Value, localizer["Notify.Unlock.Body"].Value));

    // CurrentUICulture is async-local: set for this call chain and restored, never left changed for the
    // caller's next render.
    private static T InUkrainian<T>(Func<T> compose)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Ukrainian;
            return compose();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
