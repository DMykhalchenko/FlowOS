using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class FilesystemMediaStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-media-tests", Guid.NewGuid().ToString("N"));

    private FilesystemMediaStore Store() =>
        new(Options.Create(new FilesystemMediaStoreOptions { RootPath = _root }));

    private static MediaContent Png() => new([10, 20, 30], "image/png");

    [Fact]
    public async Task PutThenGet_RoundTripsBytesAndContentType()
    {
        var store = Store();
        var reference = MediaRef.From("abc123");

        await store.PutAsync(reference, MediaVariant.Original, Png());
        var read = await store.GetAsync(reference, MediaVariant.Original);

        Assert.NotNull(read);
        Assert.Equal(Png().Bytes, read!.Bytes);
        Assert.Equal("image/png", read.ContentType);
    }

    [Fact]
    public async Task Get_ReturnsNullForMissingRendition()
    {
        Assert.Null(await Store().GetAsync(MediaRef.From("missing"), MediaVariant.Thumbnail));
    }

    [Fact]
    public async Task Delete_RemovesAllVariants_AndIsIdempotent()
    {
        var store = Store();
        var reference = MediaRef.From("xyz789");
        await store.PutAsync(reference, MediaVariant.Original, Png());
        await store.PutAsync(reference, MediaVariant.Thumbnail, Png());

        await store.DeleteAsync(reference);
        await store.DeleteAsync(reference);

        Assert.Null(await store.GetAsync(reference, MediaVariant.Original));
        Assert.Null(await store.GetAsync(reference, MediaVariant.Thumbnail));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData("..")]
    public async Task Put_RejectsKeyThatEscapesRoot(string key)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Store().PutAsync(MediaRef.From(key), MediaVariant.Original, Png()));
        Assert.Equal("media.invalid_key", ex.Message);
    }

    [Fact]
    public void Constructor_RejectsEmptyRoot()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => new FilesystemMediaStore(Options.Create(new FilesystemMediaStoreOptions { RootPath = "" })));
        Assert.Equal("media.filesystem_root_required", ex.Message);
    }

    // #12136 — the orphan sweep lists the store by scope prefix: one entry per asset folder, with when it was written.
    [Fact]
    public async Task List_ReturnsEachAssetUnderThePrefix_OncePerAsset_WithItsLastWrite()
    {
        var store = Store();
        await store.PutAsync(MediaRef.From("p.aaa"), MediaVariant.Original, Png());
        await store.PutAsync(MediaRef.From("p.aaa"), MediaVariant.Thumbnail, Png());
        await store.PutAsync(MediaRef.From("p.bbb"), MediaVariant.Original, Png());
        await store.PutAsync(MediaRef.From("t.ccc"), MediaVariant.Original, Png());
        var written = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        foreach (var file in Directory.GetFiles(Path.Combine(_root, "p.bbb")))
            File.SetLastWriteTimeUtc(file, written);

        var listed = await store.ListAsync("p.").ToListAsync();

        Assert.Equal(["p.aaa", "p.bbb"], listed.Select(a => a.Reference.Key).Order());
        Assert.Equal(new DateTimeOffset(written), listed.Single(a => a.Reference.Key == "p.bbb").LastModified);
    }

    [Fact]
    public async Task List_OfAStoreWithNoRootYet_IsEmpty()
    {
        Assert.Empty(await Store().ListAsync("p.").ToListAsync());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
