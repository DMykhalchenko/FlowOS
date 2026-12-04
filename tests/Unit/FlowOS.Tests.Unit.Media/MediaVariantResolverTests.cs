using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaVariantResolverTests
{
    private static readonly MediaRef Ref = MediaRef.From("p." + new string('a', 32) + "." + new string('b', 32));

    private sealed class MemoryStore : IMediaStore
    {
        public Dictionary<MediaVariant, MediaContent> Items { get; } = [];

        public Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default)
        {
            Items[variant] = content;
            return Task.CompletedTask;
        }

        public Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.GetValueOrDefault(variant));

        public Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default)
        {
            Items.Clear();
            return Task.CompletedTask;
        }

        public IAsyncEnumerable<StoredMediaAsset> ListAsync(string keyPrefix, CancellationToken cancellationToken = default) =>
            AsyncEnumerable.Empty<StoredMediaAsset>();
    }

    [Fact]
    public async Task MissingVariantOfAnOldUpload_IsRenderedOnceAndStored()
    {
        var store = new MemoryStore();
        store.Items[MediaVariant.Original] = SkiaMediaVariantGeneratorTests.Jpeg(3200, 2000);

        var first = await new MediaVariantResolver(store).ResolveAsync(Ref, MediaVariant.Medium);

        Assert.Equal("image/webp", first?.ContentType);
        Assert.Same(first, store.Items[MediaVariant.Medium]);

        var second = await new MediaVariantResolver(store).ResolveAsync(Ref, MediaVariant.Medium);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task AThumbnailStoredAsTheOriginalBytes_IsRenderedAgainAndReplaced()
    {
        var store = new MemoryStore();
        var original = SkiaMediaVariantGeneratorTests.Jpeg(3200, 2000);
        store.Items[MediaVariant.Original] = original;
        store.Items[MediaVariant.Thumbnail] = original;

        var served = await new MediaVariantResolver(store).ResolveAsync(Ref, MediaVariant.Thumbnail);

        Assert.Equal("image/webp", served?.ContentType);
        Assert.True(served!.Length < original.Length);
        Assert.Same(served, store.Items[MediaVariant.Thumbnail]);
    }

    [Fact]
    public async Task AStoredRenditionNoWiderThanItsWidth_IsServedAsStored()
    {
        var store = new MemoryStore();
        var original = SkiaMediaVariantGeneratorTests.Jpeg(3200, 2000);
        store.Items[MediaVariant.Original] = original;
        var rendition = new SkiaMediaVariantGenerator().Generate(original)[MediaVariant.Thumbnail];
        store.Items[MediaVariant.Thumbnail] = rendition;

        Assert.Same(rendition, await new MediaVariantResolver(store).ResolveAsync(Ref, MediaVariant.Thumbnail));
    }

    [Fact]
    public async Task VariantWiderThanTheSource_ServesTheOriginal()
    {
        var store = new MemoryStore();
        var original = SkiaMediaVariantGeneratorTests.Jpeg(500, 300);
        store.Items[MediaVariant.Original] = original;

        var served = await new MediaVariantResolver(store).ResolveAsync(Ref, MediaVariant.Large);

        Assert.Same(original, served);
        Assert.DoesNotContain(MediaVariant.Large, store.Items.Keys);
    }

    [Fact]
    public async Task MissingAsset_IsNull()
    {
        Assert.Null(await new MediaVariantResolver(new MemoryStore()).ResolveAsync(Ref, MediaVariant.Medium));
    }
}
