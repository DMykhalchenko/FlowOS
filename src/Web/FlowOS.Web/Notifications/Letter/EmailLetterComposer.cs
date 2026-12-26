// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Web.Localization;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// Turns a resolved template — the subject and body the `Email.*` resx pipeline already produces — into the
/// HTML half of a `multipart/alternative` message. Every policy decision lives here; the renderer decides
/// only markup.
/// </summary>
/// <remarks>
/// Every method answers <c>null</c> rather than throwing when a letter cannot be built. The caller then
/// sends exactly the plain-text message it sent before this existed, which is why wiring the shell in cannot
/// lose a notification: the HTML part is an ADDITION to a message that already works.
/// </remarks>
internal interface IEmailLetterComposer
{
    /// <param name="absoluteLink">
    /// A destination the template carries itself, as the two auth mails do (`{0}` in their body). It wins
    /// over the resolver and is the only way a letter can point outside the app's own routes.
    /// </param>
    /// <param name="callToActionText">
    /// The button's words, when the caller holds copy this composer's localizer cannot see — the auth mails
    /// resolve from `PublicResource`, everything else from `SharedResource`.
    /// </param>
    /// <param name="origin">
    /// An absolute origin the CALLER already resolved, which wins over configuration. The two auth mails
    /// have one — `AccountEndpoints.ResolveAccountBaseUrl`, which falls back to the request's own scheme and
    /// host — and it is strictly better than what this composer can find on its own: it exists even when
    /// neither config key is set, and it cannot disagree with the origin the CTA link was built from. The
    /// dispatch workers pass nothing, because a background worker has no request to take one from.
    /// </param>
    string? Compose(
        string templateKey,
        string subject,
        string body,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? absoluteLink = null,
        string? callToActionText = null,
        string? origin = null);

    /// <param name="header">`Notifications.Digest.Header`, already formatted with the item count.</param>
    string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items);
}

/// <param name="TemplateKey">Decides the entry's own mood — a digest does not flatten its contents.</param>
internal sealed record EmailLetterDigestItem(string TemplateKey, string Subject, string Body);

internal sealed class EmailLetterComposer : IEmailLetterComposer
{
    // Long enough to fill the preview line in every inbox that shows one, short enough that no client
    // truncates mid-thought more often than the inbox itself would.
    private const int PreheaderLength = 90;

    private const string PreferencesRoute = "/settings?active=notifications";
    private const string PrivacyRoute = "/privacy";
    private const string WordmarkLightPath = "/brand/wordmark-light@2x.png";
    private const string WordmarkDarkPath = "/brand/wordmark-dark@2x.png";

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly EmailOptions _emailOptions;
    private readonly PricingMerchantOptions _merchant;
    private readonly ILogger<EmailLetterComposer> _logger;
    private readonly string? _baseUrl;

    public EmailLetterComposer(
        IStringLocalizer<SharedResource> localizer,
        IOptions<EmailOptions> emailOptions,
        IOptions<PricingCatalogueOptions> pricing,
        IConfiguration configuration,
        ILogger<EmailLetterComposer> logger)
    {
        _localizer = localizer;
        _emailOptions = emailOptions.Value;
        _merchant = pricing.Value.Merchant;
        _logger = logger;

        // `Account:BaseUrl` first: it is already "the origin a person follows a link to from an email",
        // configured for exactly that by the password-reset path. `Seo:BaseUrl` is the same origin declared
        // for crawlers and is the sensible fallback where only it is set.
        //
        // A background worker has no HttpRequest to fall back to, so unlike AccountEndpoints there is no
        // third option here — and a letter cannot be built without one. Both the wordmark and the CTA need
        // an ABSOLUTE URL: a relative `src` in a mail client resolves against the client's own origin, so
        // the mark is a broken-image box and the button is a dead link.
        //
        // WHITESPACE, NOT NULL — `??` is the wrong operator here and the difference is a production outage.
        // Both deploy composes declare `Account__BaseUrl: ${Account__BaseUrl:-}`, so on a host whose .env
        // does not set it the variable still EXISTS in the container with an empty value, and .NET's
        // environment provider surfaces that as "" rather than null. `??` would then select the empty
        // string, never reach Seo:BaseUrl, and silently drop the HTML half of every letter — on prod
        // especially, which sets no Account__BaseUrl at all. Every other reader of these keys
        // (AccountEndpoints, SitemapEndpoints, RobotsTxtEndpoints) guards with IsNullOrWhiteSpace; this is
        // the same guard, and staging could never have shown the bug because staging sets the value.
        _baseUrl = FlowOS.Web.Presentation.PublicOrigin.Configured(configuration);
    }

    private static string? FirstConfigured(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate.Trim().TrimEnd('/');
        }

        return null;
    }

    public string? Compose(
        string templateKey,
        string subject,
        string body,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? absoluteLink = null,
        string? callToActionText = null,
        string? origin = null)
    {
        if (!TryBaseUrl(FirstConfigured(origin), out var baseUrl))
            return null;

        if (!EmailLetterMoodMap.TryResolveMood(templateKey, out var mood))
        {
            // An arbitrary key — the admin "send" tool and POST /notifications/request both accept one — has
            // no anatomy we can claim to know. Plain text, rather than a stranger's message under a FlowOS
            // wordmark with an eyebrow asserting what kind of letter it is.
            _logger.LogDebug("No EmailLetter mood for template key {TemplateKey}; sending plain text only.", templateKey);
            return null;
        }

        var prose = Paragraphs(body);
        var postscript = default(string?);

        if (mood is EmailLetterMood.Key && absoluteLink is not null)
        {
            // The link IS the message, so it becomes the button and stops being a raw URL in the prose;
            // the trailing "if it wasn't you" paragraph is the security note the mood requires, and both
            // auth bodies already end in exactly that. Nothing is invented and nothing is dropped — the
            // plain-text alternative still carries the URL inline for a client that renders no HTML.
            //
            // A LINE, not a paragraph: in both bodies the `{0}` sits on its own line after the lead-in
            // sentence, separated by a single `\n` — `Open this link to choose a new one:\n{0}`. Dropping
            // whole paragraphs instead would have dropped the lead-in with it, or (more likely) matched
            // nothing at all and left the raw URL beside the button.
            prose = WithoutLink(prose, absoluteLink);

            if (prose.Count > 1)
            {
                postscript = string.Join(" ", prose[^1].Lines);
                prose = [.. prose.Take(prose.Count - 1)];
            }
        }
        else if (mood is EmailLetterMood.Refusal)
        {
            // The mood's only action is `reply` (spec §The six moods, mood 6), so the postscript asks for
            // one exactly when the message will carry a Reply-To — the same EmailLetterReplyTo call the
            // dispatch worker sets the header from. Where no address is configured the letter falls back to
            // the sentence that promises nothing of the reader: a deployment without the header must not
            // point a refused person at `no-reply@`.
            if (EmailLetterReplyTo.IsMisconfigured(_emailOptions))
            {
                // Said out loud, because degrading silently is how «a person will be in touch» would sit
                // there for months looking like a deliberate choice. Deliberately NOT a throw: this letter
                // still goes out, and the alternative is losing a refusal notification permanently.
                _logger.LogWarning(
                    "Email:ReplyToAddress is configured but is not an address, so the ВІДМОВА letter carries " +
                    "no Reply-To and falls back to the postscript that asks nothing of the reader.");
            }

            postscript = Localized(EmailLetterReplyTo.For(templateKey, _emailOptions) is null
                ? "Email.Postscript.Refusal"
                : "Email.Postscript.Refusal.Reply");
        }

        var facts = FactRows(templateKey, mood, parameters);
        var eyebrow = Eyebrow(mood);
        EmailLetterLink? footerAction = null;
        if (templateKey == SeekMatchNotificationHandler.TemplateKey)
        {
            // Board SeekMatchEmail: what was searched as the eyebrow, the request's term under the button, «Закрити запит» in the footer.
            eyebrow = parameters?.GetValueOrDefault("Searched") is { } searched
                ? $"{Localized("Email.seek.match.Eyebrow")} · {searched}"
                : Localized("Email.seek.match.Eyebrow");
            postscript = parameters?.GetValueOrDefault("ValidUntil") is { } until
                ? Localized("Email.seek.match.Postscript").Replace("{ValidUntil}", until, StringComparison.Ordinal)
                : null;
            footerAction = new EmailLetterLink(Localized("Email.seek.match.Close"), baseUrl + FlowOS.Web.Relationships.SeekRoutes.MyRequestsPath);
        }
        if (templateKey == PrivacyNotificationTemplateKeys.DeletionSpaceReminder)
            eyebrow = Localized($"Email.{templateKey}.Eyebrow");
        var cta = ResolveCallToAction(templateKey, mood, parameters, baseUrl, absoluteLink, callToActionText);

        return EmailLetterRenderer.Render(new EmailLetterContent(
            mood,
            Language,
            eyebrow,
            // From the CLEANED prose, not the raw body. КЛЮЧ strips the raw-URL line, and computing the
            // preview before that let the reset link bleed into it: Email.ConfirmEmail.Body's first line is
            // 88 characters, so a 90-character window ended "… recover your account: h…" — the inbox
            // preview trailing off into a URL.
            Preheader(prose),
            subject,
            subject,
            prose,
            facts,
            DigestEntries: [],
            cta,
            postscript,
            baseUrl + WordmarkLightPath,
            baseUrl + WordmarkDarkPath,
            FooterIdentity,
            FooterReason(templateKey),
            FooterRequisites,
            PrivacyPolicy(baseUrl),
            OptOut(templateKey, baseUrl),
            footerAction));
    }

    public string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items)
    {
        if (!TryBaseUrl(callerOrigin: null, out var baseUrl) || items.Count == 0)
            return null;

        var entries = items
            .Select(item => EmailLetterMoodMap.TryResolveMood(item.TemplateKey, out var itemMood)
                ? new EmailLetterDigestEntry(itemMood, Eyebrow(itemMood), item.Subject, Paragraphs(item.Body))
                : null)
            .OfType<EmailLetterDigestEntry>()
            .ToArray();

        // All-or-nothing rather than a partial digest: the rows are all marked sent on one outcome, so a
        // letter that silently omitted the unmapped ones would tell the reader about three of five updates
        // and record five as delivered.
        if (entries.Length != items.Count)
        {
            _logger.LogDebug("A digest item has no EmailLetter mood; sending the digest as plain text only.");
            return null;
        }

        // A digest's own mood is always РУХ, whatever its contents: it reports that things moved and asks
        // nothing. Operational, because digest batching only ever applies to opt-out-able notifications.
        return EmailLetterRenderer.Render(new EmailLetterContent(
            EmailLetterMood.Movement,
            Language,
            Eyebrow(EmailLetterMood.Movement),
            Preheader([new EmailLetterParagraph([header])]),
            // The digest is the one letter whose title and headline differ: the message SUBJECT is «Your
            // FlowOS digest», while the headline counts the updates («You have 3 update(s):»). An ordinary
            // letter passes the same string twice, which is why this was easy to miss — the parameter was
            // accepted and then silently dropped, and the tab said "You have 3 update(s):".
            subject,
            header,
            Prose: [],
            Facts: [],
            entries,
            CallToAction: null,
            Postscript: null,
            baseUrl + WordmarkLightPath,
            baseUrl + WordmarkDarkPath,
            FooterIdentity,
            Localized("Email.Footer.Reason.Operational"),
            FooterRequisites,
            PrivacyPolicy(baseUrl),
            new EmailLetterLink(Localized("Email.Footer.Preferences"), baseUrl + PreferencesRoute)));
    }

    private bool TryBaseUrl(string? callerOrigin, out string baseUrl)
    {
        baseUrl = callerOrigin ?? _baseUrl ?? string.Empty;

        if (baseUrl.Length > 0)
            return true;

        _logger.LogWarning(
            "No Account:BaseUrl or Seo:BaseUrl is configured, so the EmailLetter shell cannot build the " +
            "absolute URLs its wordmark and button need. Mail is being sent as plain text only.");
        return false;
    }

    /// <summary>
    /// The `lang` the letter declares — the language its COPY is actually in, not the culture the thread
    /// happens to carry.
    /// </summary>
    /// <remarks>
    /// These are usually the same and the difference matters exactly where it is hardest to notice. The
    /// dispatch workers run outside a request, so `UseFlowOsRequestLocalization` never touches them and
    /// `CurrentUICulture` is whatever the host process defaults to. On a machine defaulting to a culture we
    /// publish no catalogue for, every string here resolves from the NEUTRAL (English) resx — while the raw
    /// two-letter code would have declared that language on the document. A screen reader would then
    /// pronounce English prose as Russian, which is the exact failure `lang` exists to prevent, arrived at
    /// by setting it. Only a culture we actually ship can be claimed; everything else is `en`, because that
    /// is what the reader will be looking at.
    /// </remarks>
    private static string Language
    {
        get
        {
            var code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return SupportedCultures.Codes.Contains(code, StringComparer.OrdinalIgnoreCase) ? code : "en";
        }
    }

    private string FooterIdentity => $"{_emailOptions.FromName} · {_emailOptions.FromAddress}";

    /// <summary>
    /// The operator behind the letter — the legal name with its registration number, then the address — read from the same
    /// <c>Pricing:Merchant</c> that /contacts and /pricing read (D42-K-E1, DEC-327), so a requisite is edited in one place. A value that is not
    /// configured leaves its line out rather than printing a placeholder.
    /// </summary>
    private IReadOnlyList<string> FooterRequisites
    {
        get
        {
            var operatorLine = string.Join(" · ", new[]
            {
                _merchant.LegalName?.Trim(),
                string.IsNullOrWhiteSpace(_merchant.RegistrationId)
                    ? null
                    : $"{Localized("Email.Footer.RegistrationPrefix")} {_merchant.RegistrationId.Trim()}",
            }.Where(part => !string.IsNullOrWhiteSpace(part)));

            return
            [
                .. new[] { operatorLine, _merchant.Address?.Trim() }.Where(line => !string.IsNullOrWhiteSpace(line)).OfType<string>(),
            ];
        }
    }

    private EmailLetterLink PrivacyPolicy(string baseUrl) =>
        new(Localized("Email.Footer.Privacy"), baseUrl + PrivacyRoute);

    private string Eyebrow(EmailLetterMood mood) => Localized($"Email.Mood.{mood}");

    /// <summary>
    /// Whether a preference governs this letter — which decides BOTH halves of the footer, because they are
    /// two statements of one fact and must never disagree.
    /// </summary>
    /// <remarks>
    /// <para>The taxonomy's own default for an unregistered key is Operational — deliberately, so an unknown
    /// key stays deliverable and opt-out-able. This answers the OPPOSITE way, and the asymmetry is the point:
    /// there, the risk is silently suppressing a message; here, it is telling someone a preference exists
    /// when it does not. The two auth mails are the live case — neither is registered.</para>
    ///
    /// <para>It has to govern the REASON line and not only the link, which a browser render of the КЛЮЧ
    /// letter is what caught: the opt-out was correctly absent, and the sentence above it still read *"this
    /// message was sent because of a notification setting on your FlowOS account"* — of a password reset,
    /// which no setting governs and none can stop. A footer that suppresses the link and keeps the sentence
    /// is worse than one that does neither, because it makes the reader look for a switch that is not there.
    /// Two reads of `IsRegistered` in two methods is how the halves came apart; one method is why they
    /// cannot.</para>
    /// </remarks>
    private static bool IsGovernedByAPreference(string templateKey) =>
        NotificationTaxonomy.IsRegistered(templateKey)
        && NotificationTaxonomy.Classify(templateKey).Category != NotificationCategory.Transactional;

    /// <summary>Why this letter arrived — a per-key line where one exists, the category's line otherwise.</summary>
    private string FooterReason(string templateKey)
    {
        var perKey = _localizer[$"Email.{templateKey}.Footer.Reason"];

        return perKey.ResourceNotFound
            ? Localized(IsGovernedByAPreference(templateKey)
                ? "Email.Footer.Reason.Operational"
                : "Email.Footer.Reason.Transactional")
            : perKey.Value;
    }

    /// <summary>
    /// The preference link, or null. Operational mail links to the preference MATRIX rather than to a
    /// one-click unsubscribe, because the preference is per-category-per-channel and a single link cannot
    /// express which one the reader meant.
    /// </summary>
    private EmailLetterLink? OptOut(string templateKey, string baseUrl) =>
        IsGovernedByAPreference(templateKey)
            ? new EmailLetterLink(Localized("Email.Footer.Preferences"), baseUrl + PreferencesRoute)
            : null;

    private IReadOnlyList<EmailLetterFactRow> FactRows(
        string templateKey, EmailLetterMood mood, IReadOnlyDictionary<string, string>? parameters)
    {
        if (parameters is null)
            return [];

        // A row whose parameter is absent is not rendered — the same direction EmailTemplateResolver takes
        // when a required parameter is missing, and for the same reason: the letter says less rather than
        // saying "{Name}".
        return
        [
            .. EmailLetterMoodMap.FactsFor(templateKey, mood)
                .Where(fact => parameters.TryGetValue(fact.ParameterKey, out var value) && !string.IsNullOrWhiteSpace(value))
                .Select(fact => new EmailLetterFactRow(
                    Localized($"Email.Fact.{fact.ParameterKey}"),
                    parameters[fact.ParameterKey],
                    fact.Kind)),
        ];
    }

    private EmailLetterLink? ResolveCallToAction(
        string templateKey,
        EmailLetterMood mood,
        IReadOnlyDictionary<string, string>? parameters,
        string baseUrl,
        string? absoluteLink,
        string? callToActionText)
    {
        if (!EmailLetterMoodMap.AllowsCallToAction(mood))
            return null;

        if (absoluteLink is not null)
            return new EmailLetterLink(callToActionText ?? Localized("Email.Cta.Open"), absoluteLink);

        // Resolve(key, storedTarget), never Resolve(key). For the three booking.host_* keys the key-only
        // overload still answers null — correctly, since that is the answer for a row written before #4139
        // — so asking the key alone would silently drop the button on exactly the letters #4139 fixed, and
        // they would look identical to the ones that never had a destination.
        var route = NotificationTarget.Resolve(
            templateKey,
            parameters?.GetValueOrDefault(NotificationParameterKeys.TargetRoute));

        // No destination → the block is OMITTED. Not rendered disabled, and not pointed at the front door:
        // a button to the front door costs the reader a click to discover the letter could not tell them
        // where to go.
        return route is null
            ? null
            : new EmailLetterLink(CallToActionText(templateKey, callToActionText), baseUrl + route);
    }

    private string CallToActionText(string templateKey, string? provided)
    {
        if (provided is not null)
            return provided;

        // Per-key copy where the action has a name of its own; the generic "open it in FlowOS" otherwise.
        // The text is the ACTION, never the destination, and never "click here".
        var perKey = _localizer[$"Email.{templateKey}.Cta"];
        return perKey.ResourceNotFound ? Localized("Email.Cta.Open") : perKey.Value;
    }

    /// <summary>The opening of the letter's prose, trimmed to the inbox preview length.</summary>
    private static string Preheader(IReadOnlyList<EmailLetterParagraph> prose)
    {
        var flat = string.Join(' ', prose
            .SelectMany(paragraph => paragraph.Lines)
            .Where(line => !string.IsNullOrWhiteSpace(line)));

        return flat.Length <= PreheaderLength ? flat : flat[..PreheaderLength].TrimEnd() + "…";
    }

    /// <summary>`\n\n` opens a paragraph, a single `\n` is a line break inside one.</summary>
    private static IReadOnlyList<EmailLetterParagraph> Paragraphs(string body) =>
    [
        .. body.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(block => new EmailLetterParagraph(
                block.Split('\n', StringSplitOptions.TrimEntries).ToArray())),
    ];

    /// <summary>Drops the line that is exactly the link, and any paragraph left with nothing in it.</summary>
    private static IReadOnlyList<EmailLetterParagraph> WithoutLink(
        IReadOnlyList<EmailLetterParagraph> paragraphs, string link) =>
    [
        .. paragraphs
            .Select(p => new EmailLetterParagraph(
                [.. p.Lines.Where(line => !string.Equals(line, link, StringComparison.Ordinal))]))
            .Where(p => p.Lines.Count > 0),
    ];

    private string Localized(string key) => _localizer[key].Value;
}
