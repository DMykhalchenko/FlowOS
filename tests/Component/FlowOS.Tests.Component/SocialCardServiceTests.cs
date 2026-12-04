using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using FlowOS.Web.SEO.SocialCards;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace FlowOS.Tests.Component;

// #7545 (DoD + owner D52-X20): a changed page gets a new card file, an unchanged one keeps its file; the card is drawn on the first request and kept; a name whose hash is not the page's current one draws nothing.
public sealed class SocialCardServiceTests
{
    private sealed class MemoryStore : IMediaStore
    {
        public Dictionary<(string Key, MediaVariant Variant), MediaContent> Files { get; } = [];
        public int Puts { get; private set; }

        public Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default)
        {
            Puts++;
            Files[(reference.Key, variant)] = content;
            return Task.CompletedTask;
        }

        public Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default) =>
            Task.FromResult(Files.GetValueOrDefault((reference.Key, variant)));

        public Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public IAsyncEnumerable<StoredMediaAsset> ListAsync(string keyPrefix, CancellationToken cancellationToken = default) =>
            AsyncEnumerable.Empty<StoredMediaAsset>();
    }

    private sealed class FakeSource(SocialCardKind kind) : ISocialCardSource
    {
        public SocialCardKind Kind => kind;
        public Dictionary<string, SocialCardModel> Pages { get; } = [];
        public int Asked { get; private set; }

        public Task<SocialCardModel?> FindAsync(string id, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(Pages.GetValueOrDefault(id));
        }
    }

    private static SocialCardModel Space(string title = "Студія «Лотос»", string? photoRef = null, params string[] lines) =>
        new(SocialCardKind.Space, "Простір", title, lines.Length > 0 ? lines : ["Йога · студія · Поділ", "Київ"], photoRef);

    private static (SocialCardService Service, MemoryStore Store, FakeSource Source) Build()
    {
        var store = new MemoryStore();
        var source = new FakeSource(SocialCardKind.Space);
        return (new SocialCardService([source], store, NullLogger<SocialCardService>.Instance), store, source);
    }

    // ── the key ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheSameContent_HasTheSameKey_AChangedTitleFactPhotoOrInitials_HasAnother()
    {
        var baseline = SocialCardKey.For(Space());

        Assert.Equal(baseline, SocialCardKey.For(Space()));
        Assert.Equal(SocialCardKey.HashLength, baseline.Length);
        Assert.NotEqual(baseline, SocialCardKey.For(Space("Студія «Лотос» 2")));
        Assert.NotEqual(baseline, SocialCardKey.For(Space(lines: ["Йога · студія · Поділ", "Львів"])));
        Assert.NotEqual(baseline, SocialCardKey.For(Space(photoRef: "p1")));
        Assert.NotEqual(SocialCardKey.For(Space(photoRef: "p1")), SocialCardKey.For(Space(photoRef: "p2")));
        Assert.NotEqual(baseline, SocialCardKey.For(Space() with { Initials = "ЛО" }));
        Assert.NotEqual(baseline, SocialCardKey.For(Space() with { Kind = SocialCardKind.Instructor }));
    }

    [Fact]
    public void WhatTheCardDoesNotShow_DoesNotChangeTheKey()
    {
        var baseline = SocialCardKey.For(Space(lines: ["один", "два", "три"]));

        // a fourth fact is not drawn; blank facts and surrounding spaces are not drawn either
        Assert.Equal(baseline, SocialCardKey.For(Space(lines: ["один", "два", "три", "чотири"])));
        Assert.Equal(baseline, SocialCardKey.For(Space(lines: ["  один ", "", "два", "три"])));
    }

    [Fact]
    public void TwoCardsWhoseTextRunsTogetherTheSameWay_DoNotShareAKey()
    {
        Assert.NotEqual(
            SocialCardKey.For(Space("A", lines: ["B", "C"])),
            SocialCardKey.For(Space("A\nB", lines: ["C"])));
    }

    [Fact]
    public void ThePath_NamesTheKind_ThePage_AndTheContent()
    {
        var model = Space();

        var path = SocialCardKey.Path(SocialCardKind.Space, "lotos-studio", model);

        Assert.Equal($"/og/space/lotos-studio-{SocialCardKey.For(model)}.png", path);
    }

    // ── the service ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheFirstRequest_DrawsAndStoresTheCard_TheSecondReadsTheFile()
    {
        var (service, store, source) = Build();
        var model = Space();
        source.Pages["lotos"] = model;
        var hash = SocialCardKey.For(model);

        var first = await service.GetAsync(SocialCardKind.Space, "lotos", hash, CancellationToken.None);
        var second = await service.GetAsync(SocialCardKind.Space, "lotos", hash, CancellationToken.None);

        Assert.NotNull(first);
        using (var bitmap = SKBitmap.Decode(first))
            Assert.Equal((1200, 630), (bitmap.Width, bitmap.Height));
        Assert.Equal(1, store.Puts);
        Assert.Equal(first, second);
        Assert.Contains(($"og-space-{hash}", MediaVariant.Original), store.Files.Keys);
    }

    // The definition of done: a changed page gets a new card file; an unchanged one keeps its file.
    [Fact]
    public async Task AChangedPage_GetsANewFile_AnUnchangedOneKeepsIts()
    {
        var (service, store, source) = Build();
        source.Pages["lotos"] = Space();
        var oldHash = SocialCardKey.For(Space());
        await service.GetAsync(SocialCardKind.Space, "lotos", oldHash, CancellationToken.None);
        await service.GetAsync(SocialCardKind.Space, "lotos", oldHash, CancellationToken.None);
        Assert.Single(store.Files);

        source.Pages["lotos"] = Space("Студія «Лотос» — нова назва");
        var newHash = SocialCardKey.For(source.Pages["lotos"]);
        var fresh = await service.GetAsync(SocialCardKind.Space, "lotos", newHash, CancellationToken.None);

        Assert.NotNull(fresh);
        Assert.Equal(2, store.Files.Count);
        Assert.NotEqual(oldHash, newHash);
        Assert.Contains(($"og-space-{oldHash}", MediaVariant.Original), store.Files.Keys);
        Assert.Contains(($"og-space-{newHash}", MediaVariant.Original), store.Files.Keys);
    }

    [Fact]
    public async Task AnOldHashOfAChangedPage_DrawsNothing()
    {
        var (service, store, source) = Build();
        var oldHash = SocialCardKey.For(Space());
        source.Pages["lotos"] = Space("Нова назва");

        var card = await service.GetAsync(SocialCardKind.Space, "lotos", oldHash, CancellationToken.None);

        Assert.Null(card);
        Assert.Equal(0, store.Puts);
    }

    [Fact]
    public async Task AnUnknownPage_AnUnknownKind_AndAForgedHash_DrawNothing()
    {
        var (service, store, source) = Build();
        source.Pages["lotos"] = Space();

        Assert.Null(await service.GetAsync(SocialCardKind.Space, "nobody", SocialCardKey.For(Space()), CancellationToken.None));
        Assert.Null(await service.GetAsync(SocialCardKind.Event, "lotos", SocialCardKey.For(Space()), CancellationToken.None));
        Assert.Null(await service.GetAsync(SocialCardKind.Space, "lotos", new string('0', SocialCardKey.HashLength), CancellationToken.None));
        Assert.Equal(0, store.Puts);
    }

    [Fact]
    public async Task APagesPhoto_IsReadFromTheStore_AndDrawn()
    {
        var (service, store, source) = Build();
        using (var photo = new SKBitmap(300, 300))
        {
            using (var canvas = new SKCanvas(photo))
                canvas.Clear(new SKColor(20, 100, 150));
            using var encoded = SKImage.FromBitmap(photo).Encode(SKEncodedImageFormat.Png, 100);
            await store.PutAsync(MediaRef.From("photo-1"), MediaVariant.Original, new MediaContent(encoded.ToArray(), "image/png"));
        }

        var model = Space(photoRef: "photo-1");
        source.Pages["lotos"] = model;

        var card = await service.GetAsync(SocialCardKind.Space, "lotos", SocialCardKey.For(model), CancellationToken.None);

        using var bitmap = SKBitmap.Decode(card);
        Assert.InRange((int)bitmap.GetPixel(992, 320).Blue, 140, 160);
    }

    // ── the endpoint ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("space", "lotos-aaaaaaaaaaaaaaaaaaaaaaaa.png", "Space", "lotos")]
    [InlineData("instructor", "olena-koval-0123456789abcdef01234567.png", "Instructor", "olena-koval")]
    [InlineData("event", "9f1c2b3a-4d5e-4f60-8a7b-1c2d3e4f5a6b-0123456789abcdef01234567.png", "Event", "9f1c2b3a-4d5e-4f60-8a7b-1c2d3e4f5a6b")]
    public void TheName_IsSplitIntoThePageAndTheHash(string kind, string file, string expectedKind, string expectedId)
    {
        Assert.True(SocialCardEndpoints.TryParse(kind, file, out var parsedKind, out var id, out var hash));
        Assert.Equal(expectedKind, parsedKind.ToString());
        Assert.Equal(expectedId, id);
        Assert.Equal(file[^28..^4], hash);
    }

    [Theory]
    [InlineData("space", "lotos.png")]
    [InlineData("space", "lotos-aaaaaaaaaaaaaaaaaaaaaaaa.jpg")]
    [InlineData("space", "lotos-AAAAAAAAAAAAAAAAAAAAAAAA.png")]
    [InlineData("space", "lotos-aaaaaaaaaaaaaaaaaaaaaaaz.png")]
    [InlineData("space", "-aaaaaaaaaaaaaaaaaaaaaaaa.png")]
    [InlineData("space", "lotosaaaaaaaaaaaaaaaaaaaaaaaaa.png")]
    [InlineData("studio", "lotos-aaaaaaaaaaaaaaaaaaaaaaaa.png")]
    public void AMalformedName_IsRefused(string kind, string file) =>
        Assert.False(SocialCardEndpoints.TryParse(kind, file, out _, out _, out _));

    [Fact]
    public async Task TheEndpoint_AnswersAPngCachedForAYear_AndA404ForAStaleName()
    {
        var (service, _, source) = Build();
        var model = Space();
        source.Pages["lotos"] = model;
        var good = $"lotos-{SocialCardKey.For(model)}.png";

        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();
        var ok = await SocialCardEndpoints.HandleAsync("space", good, service, CancellationToken.None);
        await ok.ExecuteAsync(context);

        Assert.Equal("image/png", context.Response.ContentType);
        Assert.Equal("public, max-age=31536000, immutable", context.Response.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", context.Response.Headers.XContentTypeOptions.ToString());
        Assert.Equal(0x89, ((MemoryStream)context.Response.Body).ToArray()[0]);

        var stale = await SocialCardEndpoints.HandleAsync("space", "lotos-" + new string('a', SocialCardKey.HashLength) + ".png", service, CancellationToken.None);
        var notFound = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        notFound.Response.Body = new MemoryStream();
        await stale.ExecuteAsync(notFound);
        Assert.Equal(404, notFound.Response.StatusCode);
    }
}
