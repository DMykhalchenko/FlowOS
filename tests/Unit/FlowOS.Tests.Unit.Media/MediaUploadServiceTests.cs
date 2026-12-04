using System.Collections.Concurrent;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaUploadServiceTests
{
    private sealed class InMemoryMediaStore : IMediaStore
    {
        public ConcurrentDictionary<(string Key, MediaVariant Variant), MediaContent> Items { get; } = new();

        public Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default)
        {
            Items[(reference.Key, variant)] = content;
            return Task.CompletedTask;
        }

        public Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.GetValueOrDefault((reference.Key, variant)));

        public Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default)
        {
            foreach (var key in Items.Keys.Where(k => k.Key == reference.Key).ToList())
                Items.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public IAsyncEnumerable<StoredMediaAsset> ListAsync(string keyPrefix, CancellationToken cancellationToken = default) =>
            AsyncEnumerable.Empty<StoredMediaAsset>();
    }

    private static MediaUploadService Service(IMediaStore store) =>
        new(store, new SkiaMediaVariantGenerator(), new MediaUploadPolicy { MaxSizeBytes = 100_000, AllowedContentTypes = ["image/png"] });

    private static MediaContent Png()
    {
        using var bitmap = new SkiaSharp.SKBitmap(1000, 600);
        bitmap.Erase(SkiaSharp.SKColors.SteelBlue);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return new MediaContent(data.ToArray(), "image/png");
    }

    private static readonly MediaScope Scope = MediaScope.ForTenant(TenantId.New());

    [Fact]
    public async Task UploadAsync_StoresEveryGeneratedVariant()
    {
        var store = new InMemoryMediaStore();

        var reference = await Service(store).UploadAsync(Png(), Scope);

        Assert.False(reference.IsEmpty);
        Assert.True(store.Items.ContainsKey((reference.Key, MediaVariant.Original)));
        Assert.True(store.Items.ContainsKey((reference.Key, MediaVariant.Thumbnail)));
    }

    [Fact]
    public async Task UploadAsync_TagsTheOwnerScopeIntoTheKey()
    {
        var reference = await Service(new InMemoryMediaStore()).UploadAsync(Png(), Scope);

        Assert.True(MediaScope.TryFromKey(reference.Key, out var parsed));
        Assert.Equal(Scope, parsed);
    }

    [Fact]
    public async Task UploadAsync_MintsADistinctKeyPerUpload()
    {
        var store = new InMemoryMediaStore();
        var service = Service(store);

        var first = await service.UploadAsync(Png(), Scope);
        var second = await service.UploadAsync(Png(), Scope);

        Assert.NotEqual(first.Key, second.Key);
    }

    [Fact]
    public async Task UploadAsync_RejectsInvalidUploadBeforeStoring()
    {
        var store = new InMemoryMediaStore();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Service(store).UploadAsync(new MediaContent([1, 2], "application/pdf"), Scope));

        Assert.Empty(store.Items);
    }
}
