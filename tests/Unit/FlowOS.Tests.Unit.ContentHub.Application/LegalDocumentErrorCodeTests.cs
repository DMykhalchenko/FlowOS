using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

/// <summary>
/// Holds the two copies of every legal-document error code to each other, and both to a sentence.
/// </summary>
/// <remarks>
/// The aggregate throws string literals (a Domain project cannot reference
/// <see cref="DomainErrorCodes"/> without inverting the layering), and the UI looks the same strings up
/// as constants. Two hand-maintained copies drift, and the drift is INVISIBLE: a renamed literal still
/// throws, still gets caught, and reaches the author as «Error: legal.whatever» — the raw code in front
/// of a person that AGENTS.md forbids, produced by code that no test was watching.
/// </remarks>
public class LegalDocumentErrorCodeTests
{
    private static LegalDocument Draft() =>
        LegalDocument.Draft(LegalDocumentKind.PrivacyPolicy, DocumentVersion.Initial, DateTimeOffset.UtcNow);

    private static LegalDocument Published()
    {
        var document = Draft();
        document.SetTranslation(LocaleCode.Create("uk"), "Політика", new LegalBody("текст"), DateTimeOffset.UtcNow);
        document.SetTranslation(LocaleCode.Create("en"), "Policy", new LegalBody("text"), new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.Zero));
        document.Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        return document;
    }

    [Fact]
    public void PublishingWithoutATranslation_RaisesTheCodeTheUiLooksUp()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Draft().Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        Assert.Equal(DomainErrorCodes.Legal.TranslationRequired, ex.Message);
    }

    [Fact]
    public void PublishingWithOneLocale_RaisesTheCodeTheUiLooksUp()
    {
        var document = Draft();
        var now = new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);
        document.SetTranslation(LocaleCode.Create("uk"), "Політика", new LegalBody("текст"), now);

        var ex = Assert.Throws<InvalidOperationException>(() => document.Publish(now, now));

        Assert.Equal(DomainErrorCodes.Legal.LocaleMissing, ex.Message);
    }

    [Fact]
    public void PublishingWithAFutureEffectiveDate_RaisesTheCodeTheUiLooksUp()
    {
        var now = DateTimeOffset.UtcNow;
        var document = Draft();
        document.SetTranslation(LocaleCode.Create("uk"), "Політика", new LegalBody("текст"), now);
        document.SetTranslation(LocaleCode.Create("en"), "Policy", new LegalBody("text"), now);

        var ex = Assert.Throws<InvalidOperationException>(() => document.Publish(now.AddDays(1), now));

        Assert.Equal(DomainErrorCodes.Legal.EffectiveDateInFuture, ex.Message);
    }

    [Fact]
    public void EditingAPublishedVersion_RaisesTheCodeTheUiLooksUp()
    {
        var document = Published();

        var ex = Assert.Throws<InvalidOperationException>(
            () => document.SetTranslation(LocaleCode.Create("en"), "Policy", new LegalBody("text"), DateTimeOffset.UtcNow));

        Assert.Equal(DomainErrorCodes.Legal.DocumentIsPublished, ex.Message);
    }

    [Fact]
    public void RepublishingAPublishedVersion_RaisesTheCodeTheUiLooksUp()
    {
        var document = Published();

        var ex = Assert.Throws<InvalidOperationException>(
            () => document.Publish(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        Assert.Equal(DomainErrorCodes.Legal.InvalidStatusTransition, ex.Message);
    }

    /// <summary>
    /// Every code an author can hit resolves to a real sentence in both cultures — not the
    /// «Error: legal.x» fallback <see cref="DomainErrorLocalizer.TryLocalize"/> exists to distinguish.
    /// </summary>
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void EveryLegalCode_HasATranslatedSentence(string culture)
    {
        var codes = typeof(DomainErrorCodes.Legal)
            .GetFields()
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(codes);

        foreach (var code in codes)
        {
            Assert.True(
                DomainErrorLocalizer.TryLocalize(code, out var message, culture),
                $"{code} has no {culture} sentence — an author would be shown the raw code.");
            Assert.NotEqual(code, message);
        }
    }

    // The control for the theory above: the same call, for a code that is deliberately not in the table.
    // Without it, "TryLocalize returned true" is equally explained by a method that returns true for
    // everything — and the loop would then pass with the whole Legal block deleted from the localizer.
    [Fact]
    public void TryLocalize_CanAlsoSayNo()
    {
        Assert.False(DomainErrorLocalizer.TryLocalize("legal.no_such_code", out _, "uk"));
    }
}
