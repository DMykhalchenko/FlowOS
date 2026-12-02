using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Web.Legal;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3540 — the seeder is the only part of the legal surface that runs on every boot in every
/// environment, which makes it the riskiest file in the change and the one that most needs cover.
/// </summary>
public sealed class LegalDocumentSeederTests
{
    private static IServiceProvider Services(ILegalDocumentRepository repository, PricingMerchantOptions? merchant = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        services.AddSingleton(Options.Create(new PricingCatalogueOptions { Merchant = merchant ?? new() }));
        return services.BuildServiceProvider();
    }

    private static Func<string, string> Reader(string body) => _ => body;

    [Fact]
    public async Task PublishesV1WhenThePlatformHasNone()
    {
        var repo = new FakeRepository();

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        Assert.Equal(4, repo.Documents.Count);
        Assert.All(repo.Documents, d => Assert.Equal(LegalDocumentStatus.Published, d.Status));
        Assert.All(repo.Documents, d => Assert.Equal(1, d.Version.Value));
        Assert.Contains(repo.Documents, d => d.Kind == LegalDocumentKind.PrivacyPolicy);
        Assert.Contains(repo.Documents, d => d.Kind == LegalDocumentKind.TermsOfService);
        Assert.Contains(repo.Documents, d => d.Kind == LegalDocumentKind.PublicOffer);
        Assert.Contains(repo.Documents, d => d.Kind == LegalDocumentKind.RefundPolicy);
        // Both locales, so a reader in either language gets the document rather than a fallback.
        Assert.All(repo.Documents, d => Assert.Equal(2, d.Translations.Count));
    }

    [Fact]
    public async Task IsIdempotentAcrossRepeatBoots()
    {
        var repo = new FakeRepository();
        var read = Reader("Body one");

        await LegalDocumentSeeder.SeedAsync(Services(repo), read);
        await LegalDocumentSeeder.SeedAsync(Services(repo), read);
        await LegalDocumentSeeder.SeedAsync(Services(repo), read);

        Assert.Equal(4, repo.Documents.Count);
    }

    // The finding this exists for: a published version is immutable, so a create-only seeder would
    // freeze v1 at the first boot that ever ran — editing the Markdown afterwards would be a silent
    // no-op with no in-product way to amend a live legal document.
    [Fact]
    public async Task ChangedTextSupersedesTheOldVersionAndPublishesTheNext()
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two — amended"), readChangeSummary: Summaries("Що змінилося у версії 2"));

        var privacy = repo.Documents.Where(d => d.Kind == LegalDocumentKind.PrivacyPolicy).ToList();
        Assert.Equal(2, privacy.Count);

        var superseded = Assert.Single(privacy, d => d.Version.Value == 1);
        Assert.Equal(LegalDocumentStatus.Superseded, superseded.Status);
        // Still readable: a consent record taken against v1 must resolve to the text that was accepted.
        Assert.Equal("Body one", superseded.FindTranslation(LocaleCode.Create("uk"))!.Body.Markdown);

        var current = Assert.Single(privacy, d => d.Version.Value == 2);
        Assert.Equal(LegalDocumentStatus.Published, current.Status);
        Assert.Equal("Body two — amended", current.FindTranslation(LocaleCode.Create("uk"))!.Body.Markdown);
    }

    private static Func<string, string?> Summaries(string text) => _ => text;

    // #11337 — a version that follows another carries its «Що змінилося» in every locale (D32-K-L2): the seeder passes previousVersionExists and takes the summaries from the files next to the text.
    [Fact]
    public async Task ABumpCarriesItsSummaryInEveryLocale()
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two"), readChangeSummary: file => "Summary of " + file);

        var current = Assert.Single(repo.Documents, d => d.Kind == LegalDocumentKind.PrivacyPolicy && d.Version.Value == 2);
        Assert.Equal("Summary of privacy-policy.uk.v2.changes.md", current.FindTranslation(LocaleCode.Create("uk"))!.ChangeSummary);
        Assert.Equal("Summary of privacy-policy.en.v2.changes.md", current.FindTranslation(LocaleCode.Create("en"))!.ChangeSummary);
        Assert.All(repo.Documents.Where(d => d.Version.Value == 2), d => Assert.All(d.Translations, t => Assert.NotNull(t.ChangeSummary)));
    }

    // The first version has nothing to say it changed.
    [Fact]
    public async Task TheFirstVersionNeedsNoSummary()
    {
        var repo = new FakeRepository();

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"), readChangeSummary: _ => null);

        Assert.All(repo.Documents, d => Assert.Equal(LegalDocumentStatus.Published, d.Status));
        Assert.All(repo.Documents.SelectMany(d => d.Translations), t => Assert.Null(t.ChangeSummary));
    }

    // Refused, not published blank: the current version stays in force, no draft of the next one is left, and nothing is superseded.
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task ABumpWithNoSummaryIsRefused_AndTheCurrentVersionStaysInForce(string? summary)
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two"), readChangeSummary: _ => summary);

        Assert.Equal(4, repo.Documents.Count);
        Assert.All(repo.Documents, d => Assert.Equal(1, d.Version.Value));
        Assert.All(repo.Documents, d => Assert.Equal(LegalDocumentStatus.Published, d.Status));
        Assert.All(repo.Documents, d => Assert.Equal("Body one", d.FindTranslation(LocaleCode.Create("uk"))!.Body.Markdown));
    }

    [Fact]
    public async Task ABumpWithASummaryInOnlyOneLocaleIsRefused()
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two"), readChangeSummary: file => file.Contains(".uk.") ? "Тільки українською" : null);

        Assert.All(repo.Documents, d => Assert.Equal(1, d.Version.Value));
        Assert.All(repo.Documents, d => Assert.Equal(LegalDocumentStatus.Published, d.Status));
    }

    // A summary longer than a plate holds is refused whole rather than cut — a cut sentence on a legal page says something else.
    [Fact]
    public async Task ABumpWithATooLongSummaryIsRefused()
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two"), readChangeSummary: _ => new string('x', LegalDocumentTranslation.ChangeSummaryMaxLength + 1));

        Assert.All(repo.Documents, d => Assert.Equal(1, d.Version.Value));
        Assert.All(repo.Documents, d => Assert.Equal(LegalDocumentStatus.Published, d.Status));
    }

    // The summary file is named by the version it describes, so the one written for v2 is not read for v3.
    [Fact]
    public async Task ASummaryIsLookedUpByTheVersionItDescribes()
    {
        var repo = new FakeRepository();
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));
        var asked = new List<string>();

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body two"), readChangeSummary: file => { asked.Add(file); return "x"; });
        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body three"), readChangeSummary: file => { asked.Add(file); return "y"; });

        Assert.Contains("terms-of-service.en.v2.changes.md", asked);
        Assert.Contains("terms-of-service.en.v3.changes.md", asked);
        Assert.Contains(repo.Documents, d => d.Kind == LegalDocumentKind.PrivacyPolicy && d.Version.Value == 3 && d.Status == LegalDocumentStatus.Published);
    }

    // #4872 — the shipped templates carry no name or tax ID as literal text; the default reader (no
    // readDocument seam) substitutes them from Pricing:Merchant at seed time.
    [Fact]
    public async Task SubstitutesConfiguredRequisitesIntoTheShippedTemplates()
    {
        var repo = new FakeRepository();
        var merchant = new PricingMerchantOptions { LegalName = "FOP Test Seller", RegistrationId = "1234567890" };

        await LegalDocumentSeeder.SeedAsync(Services(repo, merchant));

        var offer = repo.Documents.Single(d => d.Kind == LegalDocumentKind.PublicOffer);
        var body = offer.FindTranslation(LocaleCode.Create("en"))!.Body.Markdown;
        Assert.Contains("FOP Test Seller", body);
        Assert.Contains("1234567890", body);
        Assert.DoesNotContain("{{Merchant", body);
    }

    // A deployment with nothing configured must never render a stale or borrowed identity — it gets an
    // explicit placeholder instead, distinguishable from a real requisite.
    [Fact]
    public async Task RendersAnExplicitPlaceholderWhenNoMerchantIsConfigured()
    {
        var repo = new FakeRepository();

        await LegalDocumentSeeder.SeedAsync(Services(repo));

        var offer = repo.Documents.Single(d => d.Kind == LegalDocumentKind.PublicOffer);
        var en = offer.FindTranslation(LocaleCode.Create("en"))!.Body.Markdown;
        var uk = offer.FindTranslation(LocaleCode.Create("uk"))!.Body.Markdown;
        Assert.Contains("Seller not configured", en);
        Assert.Contains("не вказано", uk);
        Assert.DoesNotContain("{{Merchant", en);
        Assert.DoesNotContain("{{Merchant", uk);
    }

    // Every failure mode must degrade to the page's "not available yet" state. Throwing here would
    // turn a missing legal document into a site that will not start.
    [Fact]
    public async Task NeverThrowsWhenTheDocumentsCannotBeRead()
    {
        var repo = new FakeRepository();

        await LegalDocumentSeeder.SeedAsync(
            Services(repo), _ => throw new FileNotFoundException("no legal file"));

        Assert.Empty(repo.Documents);
    }

    [Fact]
    public async Task NeverThrowsWhenThePersistenceLayerFails()
    {
        var repo = new FakeRepository { ThrowOnSave = true };

        await LegalDocumentSeeder.SeedAsync(Services(repo), Reader("Body one"));
    }

    private sealed class FakeRepository : ILegalDocumentRepository
    {
        public List<LegalDocument> Documents { get; } = [];
        public bool ThrowOnSave { get; init; }

        // Projects off the same store FindPublishedAsync reads, so the fake cannot answer the two
        // questions differently the way two independent stubs would.
        public Task<PublishedLegalEdition?> FindPublishedEditionAsync(LegalDocumentKind kind, CancellationToken ct)
            => FindPublishedAsync(kind, ct).ContinueWith(
                t => t.Result is { EffectiveFrom: { } from } d
                    ? new PublishedLegalEdition(d.Id.Value, d.Version.Value, from)
                    : null,
                ct, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        public Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct) =>
            Task.FromResult(Documents.SingleOrDefault(
                d => d.Kind == kind && d.Status == LegalDocumentStatus.Published));

        public Task<LegalDocument?> FindAnnouncedAsync(LegalDocumentKind kind, CancellationToken ct) =>
            Task.FromResult(Documents.SingleOrDefault(d => d.Kind == kind && d.Status == LegalDocumentStatus.Announced));

        public Task<IReadOnlyList<LegalDocument>> GetAnnouncedDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LegalDocument>>([.. Documents.Where(d => d.Status == LegalDocumentStatus.Announced && d.EffectiveFrom <= now).Take(batchSize)]);

        public Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct) =>
            Task.FromResult(Documents.SingleOrDefault(d => d.Kind == kind && d.Version == version));

        public Task<LegalDocument?> FindDraftAsync(LegalDocumentKind kind, CancellationToken ct) =>
            Task.FromResult(Documents.SingleOrDefault(
                d => d.Kind == kind && d.Status == LegalDocumentStatus.Draft));

        public Task<LegalDocument?> FindByIdAsync(LegalDocumentId id, CancellationToken ct) =>
            Task.FromResult(Documents.SingleOrDefault(d => d.Id == id));

        public Task<IReadOnlyList<LegalDocument>> ListAsync(LegalDocumentKind kind, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LegalDocument>>(
                [.. Documents.Where(d => d.Kind == kind).OrderByDescending(d => d.Version.Value)]);

        public Task AddAsync(LegalDocument document, CancellationToken ct)
        {
            Documents.Add(document);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) =>
            ThrowOnSave ? Task.FromException(new InvalidOperationException("save failed")) : Task.CompletedTask;

        // Unreached: the seeder opens no transaction, so nothing in this file exercises this path — it is
        // a pass-through rather than a no-op only so that it cannot swallow a throw if the seeder ever
        // does. Said plainly because a comment about honouring exceptions reads like coverage of a
        // behaviour, and there is none here to have.
        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct) =>
            await work(ct).ConfigureAwait(false);
    }
}
