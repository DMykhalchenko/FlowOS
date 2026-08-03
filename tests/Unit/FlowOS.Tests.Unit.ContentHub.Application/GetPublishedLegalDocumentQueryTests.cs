using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

public class GetPublishedLegalDocumentQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);

    private static LegalDocument Published(params (string Locale, string Title)[] locales)
    {
        var document = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, Now);
        foreach (var (locale, title) in locales)
            document.SetTranslation(LocaleCode.Create(locale), title, new LegalBody($"Body {locale}"), Now);
        document.Publish(Now, Now);
        return document;
    }

    private static GetPublishedLegalDocumentQueryHandler HandlerFor(LegalDocument? document) =>
        new(new FakeLegalDocumentRepository(document));

    [Fact]
    public async Task ReturnsNullWhenNothingIsPublished()
    {
        var handler = HandlerFor(null);

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk"), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ServesTheRequestedLocaleWhenItExists()
    {
        var handler = HandlerFor(Published(("uk", "Політика приватності"), ("en", "Privacy Policy")));

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "en", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("en", result.Locale);
        Assert.Equal("Privacy Policy", result.Title);
    }

    // A legal document must never render blank because one translation is late — serving the wrong
    // language is recoverable, serving nothing is not.
    [Fact]
    public async Task FallsBackToTheDefaultLocaleWhenTheRequestedOneIsMissing()
    {
        var handler = HandlerFor(Published(("uk", "Політика приватності")));

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "en", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("uk", result.Locale);
    }

    [Fact]
    public async Task FallsBackToAnyTranslationWhenNeitherRequestedNorDefaultExists()
    {
        var handler = HandlerFor(Published(("en", "Privacy Policy")));

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "de", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("en", result.Locale);
    }

    // A culture string arriving from a request header is untrusted input. A malformed one must fall
    // through the chain, not throw on an anonymous route.
    [Theory]
    [InlineData("")]
    [InlineData("not-a-locale")]
    public async Task AMalformedRequestedLocaleFallsBackInsteadOfThrowing(string requested)
    {
        var handler = HandlerFor(Published(("uk", "Політика приватності")));

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, requested, "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("uk", result.Locale);
    }

    [Fact]
    public async Task CarriesTheVersionAndEffectiveDateTheReaderMustSee()
    {
        var handler = HandlerFor(Published(("uk", "Політика приватності")));

        var result = await handler.HandleAsync(
            new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, result.Version);
        Assert.Equal(Now, result.EffectiveFrom);
    }

    private sealed class FakeLegalDocumentRepository : ILegalDocumentRepository
    {
        private readonly LegalDocument? _published;

        public FakeLegalDocumentRepository(LegalDocument? published) => _published = published;

        public Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct) =>
            Task.FromResult(_published is not null && _published.Kind == kind ? _published : null);

        public Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct) =>
            Task.FromResult(_published is not null && _published.Kind == kind && _published.Version == version
                ? _published
                : null);

        public Task AddAsync(LegalDocument document, CancellationToken ct) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
