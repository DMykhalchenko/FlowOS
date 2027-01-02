using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Infrastructure;

// Regression for #4089: the Image and Gallery payloads are `readonly record struct`s with get-only
// properties, which System.Text.Json serializes correctly but rehydrates as all-default — the saved
// gallery came back with the right item count and every field empty. The converters are read off the
// real DbContext models so these assertions cover what EF actually runs, not a parallel copy.
public sealed class ContentBlockPayloadConversionTests
{
    public static TheoryData<string> Contexts => new() { "tenant", "platform" };

    private static ValueConverter Converter(string context, string property)
    {
        DbContext ctx = context == "tenant"
            ? new ContentHubDbContext(new DbContextOptionsBuilder<ContentHubDbContext>()
                .UseNpgsql("Host=localhost;Database=model-only").Options)
            : new ContentHubPlatformDbContext(new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
                .UseNpgsql("Host=localhost;Database=model-only").Options);

        using (ctx)
        {
            return ctx.Model.FindEntityType(typeof(ContentBlock))!.FindProperty(property)!.GetValueConverter()!;
        }
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Gallery_RoundTrip_PreservesEveryItemField(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Gallery));
        GalleryPayload? payload = new GalleryPayload(
        [
            new GalleryItem("media-1", "alt-1", "caption-1"),
            new GalleryItem("media-2", "alt-2", null),
            new GalleryItem("media-3", "alt-3", "caption-3"),
        ]);

        var restored = (GalleryPayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Equal(3, restored.Value.Items.Count);
        Assert.Equal(["media-1", "media-2", "media-3"], restored.Value.Items.Select(i => i.MediaRef));
        Assert.Equal(["alt-1", "alt-2", "alt-3"], restored.Value.Items.Select(i => i.AltText));
        Assert.Equal(["caption-1", null, "caption-3"], restored.Value.Items.Select(i => i.Caption));
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Gallery_RoundTrip_PreservesEmptyList(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Gallery));
        GalleryPayload? payload = new GalleryPayload([]);

        var restored = (GalleryPayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Empty(restored.Value.Items);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Gallery_NullPayload_StaysNull(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Gallery));

        Assert.Null(converter.ConvertToProvider(null));
        Assert.Null(converter.ConvertFromProvider(null));
    }

    // The stored column format is unchanged, so no data migration is needed — a row written by the
    // previous converter must still read back with its values.
    [Theory]
    [MemberData(nameof(Contexts))]
    public void Gallery_ReadsRowWrittenInTheStoredFormat(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Gallery));
        const string stored = """[{"MediaRef":"media-1","AltText":"alt-1","Caption":"caption-1"}]""";

        var restored = (GalleryPayload?)converter.ConvertFromProvider(stored);

        Assert.NotNull(restored);
        var item = Assert.Single(restored.Value.Items);
        Assert.Equal("media-1", item.MediaRef);
        Assert.Equal("alt-1", item.AltText);
        Assert.Equal("caption-1", item.Caption);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Image_RoundTrip_PreservesEveryField(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Image));
        ImagePayload? payload = new ImagePayload("media-1", "alt-1", "caption-1");

        var restored = (ImagePayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Equal("media-1", restored.Value.MediaRef);
        Assert.Equal("alt-1", restored.Value.AltText);
        Assert.Equal("caption-1", restored.Value.Caption);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Image_RoundTrip_PreservesNullCaption(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Image));
        ImagePayload? payload = new ImagePayload("media-1", "alt-1", null);

        var restored = (ImagePayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Equal("media-1", restored.Value.MediaRef);
        Assert.Null(restored.Value.Caption);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Image_NullPayload_StaysNull(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Image));

        Assert.Null(converter.ConvertToProvider(null));
        Assert.Null(converter.ConvertFromProvider(null));
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Image_ReadsRowWrittenInTheStoredFormat(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Image));
        const string stored = """{"MediaRef":"media-1","AltText":"alt-1","Caption":null}""";

        var restored = (ImagePayload?)converter.ConvertFromProvider(stored);

        Assert.NotNull(restored);
        Assert.Equal("media-1", restored.Value.MediaRef);
        Assert.Equal("alt-1", restored.Value.AltText);
        Assert.Null(restored.Value.Caption);
    }

    // #4593 — a CTA that addresses a tenant fact round-trips as the fact, never a resolved href: the
    // whole point is that nothing is baked in until render time.
    [Theory]
    [MemberData(nameof(Contexts))]
    public void Cta_RoundTrip_PreservesTenantFactAddress(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Cta));
        CtaPayload? payload = CtaPayload.AddressingFact("Зателефонувати", TenantFact.Telephone);

        var restored = (CtaPayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Equal(CtaHrefKind.TenantFact, restored.Value.HrefKind);
        Assert.Equal(TenantFact.Telephone, restored.Value.Fact);
        Assert.Null(restored.Value.Url);
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Cta_RoundTrip_PreservesLiteral(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Cta));
        CtaPayload? payload = CtaPayload.Literal("Instagram", "https://www.instagram.com/syntez.yoga");

        var restored = (CtaPayload?)converter.ConvertFromProvider(converter.ConvertToProvider(payload));

        Assert.NotNull(restored);
        Assert.Equal(CtaHrefKind.Literal, restored.Value.HrefKind);
        Assert.Equal("https://www.instagram.com/syntez.yoga", restored.Value.Url);
    }

    // A row written before #4593 introduced the "url:"/"fact:" prefix has neither — it must still load
    // (a public page must not 500 on an unconverted row) even though it happens to be exactly the
    // shape INV-CONTENT-004 now forbids for a NEW write.
    [Theory]
    [MemberData(nameof(Contexts))]
    public void Cta_ReadsLegacyRowPredatingThePrefix_EvenWhenItIsATelLiteral(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Cta));
        const string legacyStored = "Зателефонувати\ntel:+380000000000";

        var restored = (CtaPayload?)converter.ConvertFromProvider(legacyStored);

        Assert.NotNull(restored);
        Assert.Equal(CtaHrefKind.Literal, restored.Value.HrefKind);
        Assert.Equal("tel:+380000000000", restored.Value.Url);
    }

    // #14085 — the same for a row with the prefix: an address the rule of today refuses is refused when the page is saved, never when it is read, or the page could not be opened to correct it.
    [Theory]
    [InlineData("tenant", "viber://chat?number=1")]
    [InlineData("tenant", "tg://resolve?domain=studio")]
    [InlineData("tenant", "javascript:void(0)")]
    [InlineData("platform", "viber://chat?number=1")]
    [InlineData("platform", "tg://resolve?domain=studio")]
    [InlineData("platform", "javascript:void(0)")]
    public void Cta_ReadsAnAddressThatIsNoLongerFollowed(string context, string url)
    {
        var converter = Converter(context, nameof(ContentBlock.Cta));

        var restored = (CtaPayload?)converter.ConvertFromProvider($"Написати\nurl:{url}");

        Assert.NotNull(restored);
        Assert.Equal(url, restored.Value.Url);
        Assert.Throws<InvalidOperationException>(() => CtaPayload.Literal("Написати", url));
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Embed_ReadsAnAddressOfAHostThatIsNotFramed(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Embed));

        var restored = (EmbedPayload?)converter.ConvertFromProvider("https://example.org/clip\nВідео");

        Assert.NotNull(restored);
        Assert.Equal("https://example.org/clip", restored.Value.Url);
        Assert.Throws<InvalidOperationException>(() => EmbedPayload.Video("https://example.org/clip", null));
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Cta_NullPayload_StaysNull(string context)
    {
        var converter = Converter(context, nameof(ContentBlock.Cta));

        Assert.Null(converter.ConvertToProvider(null));
        Assert.Null(converter.ConvertFromProvider(null));
    }
}
