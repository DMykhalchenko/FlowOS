// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Localization;

/// <summary>
/// The culture an outbound notification is RENDERED in. A dispatch worker runs outside a request, so
/// <c>UseFlowOsRequestLocalization</c> never touches it and <see cref="CultureInfo.CurrentUICulture"/> is
/// whatever the host process happens to default to — which on a container carrying no <c>LANG</c> at all
/// resolves every key from the neutral (English) resx (#4681). That is not a fallback anyone chose: it made
/// a Ukrainian-market product send English letters while the Ukrainian copy sat in
/// <c>SharedResource.uk.resx</c>, unselected.
/// </summary>
/// <remarks>
/// <para>The request pipeline answers the same question with a chain — user setting → cookie → default
/// (Ukrainian, #2909). A worker has neither of the first two: nothing on
/// <c>notifications.notification_requests</c>, and nothing on an account, carries a person's language, so a
/// recipient's culture is today unrepresentable rather than merely unset. So this applies the LAST link of
/// that chain, deliberately and visibly, instead of inheriting the process's.</para>
///
/// <para>The per-recipient link is what #1015 (a persisted per-user language) exists to supply; when it
/// lands, it is passed here rather than added at each call site — which is why this takes a culture at all
/// instead of hard-coding one. The Telegram and Messenger channels already do address a recipient by
/// language (their bindings carry a <c>LanguageCode</c> the platform told us); email is the channel with no
/// such source.</para>
/// </remarks>
internal static class NotificationCulture
{
    /// <summary>
    /// Renders in <paramref name="recipientCulture"/> when a recipient's own language is known, and in the
    /// product default otherwise. Unsupported values fall back to the default for the same reason
    /// <see cref="UserSettingRequestCultureProvider"/> ignores them: a culture we ship no catalogue for
    /// resolves to English anyway, only less visibly.
    /// </summary>
    public static Scope Render(string? recipientCulture = null) => new(Of(recipientCulture));

    /// <summary>
    /// The same culture as a <see cref="CultureInfo"/>, for the one thing a scope cannot cover: a parameter
    /// VALUE formatted at REQUEST time, before the letter exists — a waitlist deadline, a next-charge date.
    /// Those are built in an outbox handler, which has no request culture either, so they used to be
    /// formatted in the process's; after this fix that would leave one string in the letter disagreeing with
    /// every other, which is a worse letter than the fully-English one it replaces.
    /// </summary>
    public static CultureInfo Of(string? recipientCulture = null)
    {
        var code = recipientCulture is not null && SupportedCultures.Codes.Contains(recipientCulture)
            ? recipientCulture
            : SupportedCultures.Default;

        return CultureInfo.GetCultureInfo(code);
    }

    /// <summary>Restores the ambient culture on dispose — a worker thread is pooled, and a culture left
    /// behind on it would leak into whatever runs there next.</summary>
    internal readonly struct Scope : IDisposable
    {
        private readonly CultureInfo _previousCulture;
        private readonly CultureInfo _previousUICulture;

        internal Scope(CultureInfo culture)
        {
            _previousCulture = CultureInfo.CurrentCulture;
            _previousUICulture = CultureInfo.CurrentUICulture;

            // Both, not only the UI culture: a letter that says «Ваш пробний період завершився» and then
            // formats its date and price the American way is half-translated.
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _previousCulture;
            CultureInfo.CurrentUICulture = _previousUICulture;
        }
    }
}
