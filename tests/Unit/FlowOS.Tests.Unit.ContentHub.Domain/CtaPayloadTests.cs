using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

// INV-CONTENT-004 / #4590 / #4593 — a phone target must address TenantFact.Telephone, resolved at
// render time, never a stored literal. This is the one chokepoint every write path (composition, the
// admin editor's save, a future importer) goes through, so the guard lives here rather than in each
// caller.
public sealed class CtaPayloadTests
{
    [Theory]
    [InlineData("tel:+380000000000")]
    [InlineData("TEL:+380000000000")]
    public void Literal_RefusesATelHref(string url) =>
        Assert.Throws<InvalidOperationException>(() => CtaPayload.Literal("Зателефонувати", url));

    [Fact]
    public void Literal_AcceptsANonTelHref()
    {
        var cta = CtaPayload.Literal("Instagram", "https://www.instagram.com/syntez.yoga");

        Assert.Equal(CtaHrefKind.Literal, cta.HrefKind);
        Assert.Equal("https://www.instagram.com/syntez.yoga", cta.Url);
        Assert.Null(cta.Fact);
    }

    [Fact]
    public void AddressingFact_CarriesNoUrlOfItsOwn()
    {
        var cta = CtaPayload.AddressingFact("Зателефонувати", TenantFact.Telephone);

        Assert.Equal(CtaHrefKind.TenantFact, cta.HrefKind);
        Assert.Equal(TenantFact.Telephone, cta.Fact);
        Assert.Null(cta.Url);
        Assert.Null(cta.LiteralUrl);
    }

    [Fact]
    public void Literal_RejectsLabelOverMaxLength() =>
        Assert.Throws<InvalidOperationException>(
            () => CtaPayload.Literal(new string('a', CtaPayload.LabelMaxLength + 1), "https://example.org"));

    [Fact]
    public void AddressingFact_RejectsLabelOverMaxLength() =>
        Assert.Throws<InvalidOperationException>(
            () => CtaPayload.AddressingFact(new string('a', CtaPayload.LabelMaxLength + 1), TenantFact.Telephone));
}
