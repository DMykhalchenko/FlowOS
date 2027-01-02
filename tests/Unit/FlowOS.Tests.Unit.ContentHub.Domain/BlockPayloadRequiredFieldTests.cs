// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public sealed class BlockPayloadRequiredFieldTests
{
    [Theory]
    [InlineData("", "https://example.org", "content.block.cta_label_required")]
    [InlineData(" ", "https://example.org", "content.block.cta_label_required")]
    [InlineData("Записатися", "", "content.block.cta_url_required")]
    [InlineData("Записатися", "javascript:alert(1)", "content.block.cta_url_invalid")]
    [InlineData("Записатися", " java\tscript:alert(1)", "content.block.cta_url_invalid")]
    public void CtaLiteral_NamesTheEmptyField(string label, string url, string code) =>
        AssertCode(code, () => CtaPayload.Literal(label, url));

    [Fact]
    public void CtaAddressingFact_WithoutALabel_NamesTheLabel() =>
        AssertCode("content.block.cta_label_required", () => CtaPayload.AddressingFact("", TenantFact.Telephone));

    [Fact]
    public void Embed_WithoutAUrl_NamesTheUrl() =>
        AssertCode("content.block.embed_url_required", () => EmbedPayload.Video("", null));

    [Theory]
    [InlineData("", "Зала", "content.block.image_required")]
    [InlineData("media/1", "", "content.block.image_alt_required")]
    public void ImageAndGalleryItem_NameTheEmptyField(string mediaRef, string altText, string code)
    {
        AssertCode(code, () => new ImagePayload(mediaRef, altText, null));
        AssertCode(code, () => new GalleryItem(mediaRef, altText, null));
    }

    private static void AssertCode(string code, Func<object> act) =>
        Assert.Equal(code, Assert.Throws<InvalidOperationException>(act).Message);
}
