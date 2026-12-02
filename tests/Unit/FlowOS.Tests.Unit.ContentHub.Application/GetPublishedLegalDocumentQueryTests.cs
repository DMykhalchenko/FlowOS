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

        // Publish needs both required locales (DEC-304 item 4). A row published before that rule holds fewer, and the read side must still serve it:
        // the missing ones are added to get through Publish and taken out again.
        var placeholders = document.MissingRequiredLocales();
        foreach (var locale in placeholders)
            document.SetTranslation(locale, "placeholder", new LegalBody("placeholder"), Now);
        document.Publish(Now, Now);
        var stored = (List<LegalDocumentTranslation>)typeof(LegalDocument)
            .GetField("_translations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(document)!;
        stored.RemoveAll(t => placeholders.Contains(t.Locale));
        return document;
    }

    private static GetPublishedLegalDocumentQueryHandler HandlerFor(LegalDocument? document) =>
        new(document is null ? new InMemoryLegalDocumentRepository() : new InMemoryLegalDocumentRepository(document));

    // #7534 (D32-K-L2): the public page is told the summary of the version it shows and the versions that were in force before it — newest first, never a draft, never itself.
    [Fact]
    public async Task ServesTheChangeSummary_AndTheEarlierVersionsNewestFirst()
    {
        var first = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(1), Now);
        first.SetTranslation(LocaleCode.Create("uk"), "П1", new LegalBody("b"), Now);
        first.SetTranslation(LocaleCode.Create("en"), "P1", new LegalBody("b"), Now);
        first.Publish(Now.AddDays(-60), Now);
        first.Supersede(Now);
        var second = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now);
        second.SetTranslation(LocaleCode.Create("uk"), "П2", new LegalBody("b"), Now, "Друга.");
        second.SetTranslation(LocaleCode.Create("en"), "P2", new LegalBody("b"), Now, "Second.");
        second.Publish(Now.AddDays(-30), Now, previousVersionExists: true);
        second.Supersede(Now);
        var third = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(3), Now);
        third.SetTranslation(LocaleCode.Create("uk"), "П3", new LegalBody("b"), Now, "Третя.");
        third.SetTranslation(LocaleCode.Create("en"), "P3", new LegalBody("b"), Now, "Third.");
        third.Publish(Now, Now, previousVersionExists: true);
        var draft = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(4), Now);
        var handler = new GetPublishedLegalDocumentQueryHandler(new InMemoryLegalDocumentRepository(first, second, third, draft));

        var result = await handler.HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(3, result.Version);
        Assert.Equal("Третя.", result.ChangeSummary);
        Assert.Equal([2, 1], result.PreviousVersions!.Select(v => v.Version));
        Assert.Equal(Now.AddDays(-30), result.PreviousVersions![0].EffectiveFrom);
    }

    // #7558 (DEC-324) — v1 in force, v2 announced for a date 20 days ahead.
    private static GetPublishedLegalDocumentQueryHandler WithAnAnnouncedVersion()
    {
        var first = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(1), Now);
        first.SetTranslation(LocaleCode.Create("uk"), "П1", new LegalBody("b"), Now);
        first.SetTranslation(LocaleCode.Create("en"), "P1", new LegalBody("b"), Now);
        first.Publish(Now.AddDays(-60), Now);
        var second = LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Create(2), Now);
        second.SetTranslation(LocaleCode.Create("uk"), "П2", new LegalBody("b2"), Now, "Код у Telegram.");
        second.SetTranslation(LocaleCode.Create("en"), "P2", new LegalBody("b2"), Now, "Code by Telegram.");
        second.Publish(Now.AddDays(20), Now, previousVersionExists: true);
        return new GetPublishedLegalDocumentQueryHandler(new InMemoryLegalDocumentRepository(first, second));
    }

    [Fact]
    public async Task AnAnnouncedVersion_RidesOnTheVersionInForce_AsTheUpcomingOne()
    {
        var result = await WithAnAnnouncedVersion().HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "en", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, result.Version);
        Assert.Null(result.InForceVersion);
        Assert.Equal(new PublicLegalUpcomingDto(2, Now.AddDays(20), "Code by Telegram."), result.Upcoming);
    }

    [Fact]
    public async Task TheAnnouncedVersionsNumber_OpensItsText_NamingTheVersionStillInForce()
    {
        var result = await WithAnAnnouncedVersion().HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk", Version: 2), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal((2, "П2", 1), (result.Version, result.Title, result.InForceVersion));
        Assert.Equal([1], result.PreviousVersions!.Select(v => v.Version));
        Assert.Null(result.Upcoming);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task AnyOtherNumber_ServesTheVersionInForce(int asked)
    {
        var result = await WithAnAnnouncedVersion().HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk", Version: asked), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal((1, (int?)null), (result.Version, result.InForceVersion));
        Assert.Equal(2, result.Upcoming!.Version);
    }

    [Fact]
    public async Task WithNothingAnnounced_ThereIsNoUpcomingVersion()
    {
        var result = await HandlerFor(Published(("uk", "Політика приватності"))).HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk", Version: 2), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result.Upcoming);
        Assert.Null(result.InForceVersion);
    }

    [Fact]
    public async Task TheFirstVersion_HasNoSummaryAndNoEarlierVersions()
    {
        var handler = HandlerFor(Published(("uk", "Політика приватності")));

        var result = await handler.HandleAsync(new GetPublishedLegalDocumentQuery(LegalDocumentKind.PrivacyPolicy, "uk", "uk"), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result.ChangeSummary);
        Assert.Empty(result.PreviousVersions!);
    }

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

}
