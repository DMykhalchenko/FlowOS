// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Legal;

/// <summary>
/// Keeps the published legal documents in step with the Markdown in this folder: publishes v1 when the
/// platform has none, and supersedes the current version with a new one when the text changes.
/// </summary>
/// <remarks>
/// <para>Runs in EVERY environment, unlike the demo scenario seeders — a deployment without a privacy
/// policy is the defect this change exists to fix (#3540), so it cannot be gated behind a dev-only
/// seed profile.</para>
///
/// <para><b>It reconciles rather than only creating, and that is the load-bearing part.</b> A published
/// version is immutable by design (editing text somebody consented to would rewrite what they agreed
/// to), so a create-only seeder would freeze v1 at the first boot that ever ran: editing the Markdown
/// and redeploying would be a silent no-op, and the only remedy would be hand-written SQL. Instead a
/// changed document supersedes the old version and publishes the next one — which is exactly the
/// versioning path the aggregate models, and the reason the version is an ordered number.</para>
///
/// <para><b>A later version ships with its «Що змінилося», or does not ship (#11337).</b> The aggregate requires a summary in every translation of a version that follows another
/// (D32-K-L2); the seeder says so by passing <c>previousVersionExists</c> and takes the summaries from the files next to the text — <c>&lt;resource&gt;.&lt;locale&gt;.v&lt;N&gt;.changes.md</c>,
/// named by the VERSION they describe, so a summary written for v2 can never be reused for v3. When any is missing the bump is refused: the current version stays in force and the error is
/// logged, which is the same degradation as every other failure here.</para>
///
/// <para><b>It can never take down a boot.</b> Every failure here — a missing file, a clock skew, two
/// replicas racing, a schema that has not been migrated yet — degrades to the page's own "not available
/// yet" state, which is already implemented. Throwing instead would turn a missing legal document into
/// a site outage.</para>
/// </remarks>
public static class LegalDocumentSeeder
{
    // Pinned rather than "now" so every environment reports the same effective date for v1 and the
    // value is reviewable in the diff. Clamped at use: a host whose clock is behind this instant would
    // otherwise trip the aggregate's future-effective-date guard and never get a policy at all.
    private static readonly DateTimeOffset V1EffectiveFrom = new(2026, 8, 3, 0, 0, 0, TimeSpan.Zero);

    private static readonly (LegalDocumentKind Kind, string Resource, (string Locale, string Title)[] Titles)[] Documents =
    [
        (LegalDocumentKind.PrivacyPolicy, "privacy-policy",
            [("uk", "Політика приватності"), ("en", "Privacy Policy")]),
        (LegalDocumentKind.TermsOfService, "terms-of-service",
            [("uk", "Умови користування"), ("en", "Terms of Service")]),

        // #4160 — acquirer-required documents: FlowOS as SELLER of the subscription, distinct from
        // TermsOfService above (which describes studio-to-client payments, not the platform sale).
        (LegalDocumentKind.PublicOffer, "public-offer",
            [("uk", "Публічна оферта"), ("en", "Public Offer")]),
        (LegalDocumentKind.RefundPolicy, "refund-policy",
            [("uk", "Політика повернення коштів"), ("en", "Refund Policy")]),
    ];

    /// <param name="readChangeSummary">
    /// Seam for tests only — reads the summary file of one translation of one version (<c>&lt;resource&gt;.&lt;locale&gt;.v&lt;N&gt;.changes.md</c>); null when there is none. Defaults to the shipped
    /// files next to the text.
    /// </param>
    /// <param name="readDocument">
    /// Seam for tests only — reads one document by file name. Defaults to the shipped Markdown with
    /// the owner's requisites substituted in from <see cref="PricingCatalogueOptions.Merchant"/> — the
    /// same configuration `/pricing` and `/contacts` already read (#4872). No fork exists per deployer:
    /// every deployment reads the identical template and fills in its own requisites.
    /// </param>
    public static async Task SeedAsync(
        IServiceProvider services, Func<string, string>? readDocument = null, Func<string, string?>? readChangeSummary = null, CancellationToken ct = default)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(LegalDocumentSeeder));

        var merchant = services.GetService<IOptions<PricingCatalogueOptions>>()?.Value.Merchant
            ?? new PricingMerchantOptions();

        try
        {
            await ReconcileAsync(services, readDocument ?? (fileName => ReadDocument(fileName, merchant)), readChangeSummary ?? ReadChangeSummary, logger, ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Deliberately swallowed: /privacy and /terms render a "not available yet" state, which is a
            // far better outcome than refusing to start the application.
            logger?.LogError(ex, "Legal documents could not be seeded; /privacy and /terms will render as unavailable.");
        }
    }

    private static async Task ReconcileAsync(
        IServiceProvider services, Func<string, string> readDocument, Func<string, string?> readChangeSummary, ILogger? logger, CancellationToken ct)
    {
        var repository = services.GetRequiredService<ILegalDocumentRepository>();
        var now = DateTimeOffset.UtcNow;
        var changed = false;

        foreach (var (kind, resource, titles) in Documents)
        {
            var translations = new List<(LocaleCode Locale, string Title, LegalBody Body)>();
            foreach (var (locale, title) in titles)
                translations.Add((LocaleCode.Create(locale), title, new LegalBody(readDocument($"{resource}.{locale}.md"))));

            var current = await repository.FindPublishedAsync(kind, ct).ConfigureAwait(false);

            if (current is not null && Matches(current, translations))
                continue;

            var version = current is null ? DocumentVersion.Initial : current.Version.Next();

            // A draft of that version already exists — someone is authoring it. Never overwrite it.
            if (await repository.FindAsync(kind, version, ct).ConfigureAwait(false) is not null)
                continue;

            // A version that follows another carries its «Що змінилося» in every translation (D32-K-L2, #11337): refused here, before the current version is touched, when one is missing.
            var summaries = current is null ? null : ChangeSummaries(resource, titles, version, readChangeSummary);
            if (current is not null && summaries is null)
            {
                logger?.LogError(
                    "Legal document {Resource} changed and its version {Version} has no «Що змінилося» for every locale ({Files}); it was NOT published and the current version stays in force.",
                    resource, version.Value, string.Join(", ", titles.Select(t => SummaryFileName(resource, t.Locale, version))));
                continue;
            }

            if (current is not null)
            {
                current.Supersede(now);
                changed = true;
            }

            var document = LegalDocument.Draft(kind, version, now);
            foreach (var (locale, title, body) in translations)
                document.SetTranslation(locale, title, body, now, summaries?[locale.Value]);

            document.Publish(EffectiveFrom(current, now), now, previousVersionExists: current is not null);
            await repository.AddAsync(document, ct).ConfigureAwait(false);
            changed = true;
        }

        if (changed)
            await repository.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    // The summary of every locale of a version, or null when any is missing, blank or longer than a plate holds (the aggregate refuses a cut one rather than cutting it).
    private static Dictionary<string, string>? ChangeSummaries(
        string resource, (string Locale, string Title)[] titles, DocumentVersion version, Func<string, string?> readChangeSummary)
    {
        var summaries = new Dictionary<string, string>();
        foreach (var (locale, _) in titles)
        {
            var text = readChangeSummary(SummaryFileName(resource, locale, version))?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > LegalDocumentTranslation.ChangeSummaryMaxLength)
                return null;

            summaries[locale] = text;
        }

        return summaries;
    }

    private static string SummaryFileName(string resource, string locale, DocumentVersion version) => $"{resource}.{locale}.v{version.Value}.changes.md";

    private static string? ReadChangeSummary(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Legal", fileName);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    // v1 carries the pinned date; a later version takes effect when it is published. Both are clamped
    // to `now` because the aggregate refuses a future effective date.
    private static DateTimeOffset EffectiveFrom(LegalDocument? current, DateTimeOffset now) =>
        current is null && V1EffectiveFrom <= now ? V1EffectiveFrom : now;

    private static bool Matches(
        LegalDocument document, IReadOnlyList<(LocaleCode Locale, string Title, LegalBody Body)> expected)
    {
        if (document.Translations.Count != expected.Count)
            return false;

        foreach (var (locale, title, body) in expected)
        {
            var existing = document.FindTranslation(locale);
            if (existing is null || existing.Title != title || existing.Body.Markdown != body.Markdown)
                return false;
        }

        return true;
    }

    private static string ReadDocument(string fileName, PricingMerchantOptions merchant)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Legal", fileName);

        if (!File.Exists(path))
            throw new InvalidOperationException(
                $"Legal document '{path}' is missing. Legal\\*.md must ship as Content with "
                + "CopyToOutputDirectory in FlowOS.Web.csproj.");

        // fileName is always "<resource>.<locale>.md" (Documents above), so the segment before the
        // extension is the locale — no separate locale parameter needed.
        var locale = Path.GetFileNameWithoutExtension(fileName).Split('.') is [_, var loc] ? loc : "en";
        return SubstituteMerchant(File.ReadAllText(path), merchant, locale);
    }

    // The templates carry no name or tax ID as literal text (#4872) — every deployment ships the same
    // Markdown and fills in its own requisites from Pricing:Merchant, the config the pricing/contacts
    // pages already read. An unconfigured deployment gets an explicit placeholder, never a stale or
    // borrowed identity: the previous DoD failure this guards against is a fork silently keeping
    // whichever owner's name was baked in at the time it was forked.
    private static string SubstituteMerchant(string text, PricingMerchantOptions merchant, string locale)
    {
        var legalName = string.IsNullOrWhiteSpace(merchant.LegalName)
            ? (locale == "uk" ? "[Продавця не вказано — налаштуйте Pricing:Merchant]" : "[Seller not configured — set Pricing:Merchant]")
            : merchant.LegalName;

        var registrationId = string.IsNullOrWhiteSpace(merchant.RegistrationId)
            ? (locale == "uk" ? "не вказано" : "not set")
            : merchant.RegistrationId;

        return text
            .Replace("{{MerchantLegalName}}", legalName, StringComparison.Ordinal)
            .Replace("{{MerchantRegistrationId}}", registrationId, StringComparison.Ordinal);
    }
}
