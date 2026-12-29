// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Web.Media;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#13784 — photos uploaded under the space's private key are copied under a public one and the row follows, against the real server (the reads go
/// through the converted key column and the write is a set-based update). The file store is the real filesystem one.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PublicPagePhotoRepublisherTests : IClassFixture<OutboxFixture>, IDisposable
{
    private readonly OutboxFixture _db;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-republish-" + Guid.NewGuid().ToString("N"));
    private readonly FilesystemMediaStore _store;

    public PublicPagePhotoRepublisherTests(OutboxFixture db)
    {
        _db = db;
        _store = new FilesystemMediaStore(Options.Create(new FilesystemMediaStoreOptions { RootPath = _root }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private ShopDbContext Shop() => new(new DbContextOptionsBuilder<ShopDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private async Task<PublicPagePhotoReport> RunAsync(IMediaStore? store = null)
    {
        await using var shop = Shop();
        await using var scheduling = Scheduling();
        return await new PublicPagePhotoRepublisher(shop, scheduling, store ?? _store, NullLogger<PublicPagePhotoRepublisher>.Instance).RunAsync(CancellationToken.None);
    }

    private async Task<MediaRef> StoredAsync(MediaScope scope)
    {
        var reference = MediaRef.From(scope.ToKey(Guid.NewGuid()));
        await _store.PutAsync(reference, MediaVariant.Original, new MediaContent([1, 2, 3], "image/png"));
        await _store.PutAsync(reference, MediaVariant.Thumbnail, new MediaContent([4], "image/webp"));
        return reference;
    }

    private async Task<Product> ProductAsync(TenantId tenant, MediaRef image)
    {
        var product = Product.Create(tenant, "Килимок", "Йога", 120000, 3);
        product.SetImage(image);
        await using var shop = Shop();
        await shop.Database.MigrateAsync();
        shop.Products.Add(product);
        await shop.SaveChangesAsync();
        return product;
    }

    private async Task<MediaRef?> ImageOfAsync(Product product)
    {
        await using var shop = Shop();
        return (await shop.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id)).Image;
    }

    [Fact]
    public async Task APrivatePhoto_IsCopiedWithItsRenditions_AndTheRowNamesTheCopy_Once()
    {
        var tenant = TenantId.New();
        var photo = await StoredAsync(MediaScope.ForTenant(tenant));
        var face = await StoredAsync(MediaScope.ForTenant(tenant));
        var product = await ProductAsync(tenant, photo);
        var instructor = StudioInstructor.Create(tenant, "Остап Гнатюк", $"/media/{face.Key}");
        await using (var write = Scheduling())
        {
            write.StudioInstructors.Add(instructor);
            await write.SaveChangesAsync();
        }

        await RunAsync();

        var publicPhoto = MediaRef.From("u" + photo.Key[1..]);
        Assert.Equal(publicPhoto, await ImageOfAsync(product));
        Assert.Equal([1, 2, 3], (await _store.GetAsync(publicPhoto, MediaVariant.Original))!.Bytes);
        Assert.Equal("image/webp", (await _store.GetAsync(publicPhoto, MediaVariant.Thumbnail))!.ContentType);
        Assert.NotNull(await _store.GetAsync(photo, MediaVariant.Original));

        await using (var read = Scheduling())
            Assert.Equal($"/media/u{face.Key[1..]}", (await read.StudioInstructors.AsNoTracking().SingleAsync(i => i.Id == instructor.Id)).AvatarUrl);
        Assert.NotNull(await _store.GetAsync(MediaRef.From("u" + face.Key[1..]), MediaVariant.Original));

        Assert.Equal(0, (await RunAsync()).Moved);
    }

    [Fact]
    public async Task APhotoWhoseFileIsGone_KeepsItsRow()
    {
        var tenant = TenantId.New();
        var lost = MediaRef.From(MediaScope.ForTenant(tenant).ToKey(Guid.NewGuid()));
        var product = await ProductAsync(tenant, lost);

        var report = await RunAsync();

        Assert.True(report.Missing >= 1);
        Assert.Equal(lost, await ImageOfAsync(product));
    }

    [Fact]
    public async Task AFileTheStoreCannotRead_DoesNotHoldBackTheOthers()
    {
        var tenant = TenantId.New();
        var one = await StoredAsync(MediaScope.ForTenant(tenant));
        var two = await StoredAsync(MediaScope.ForTenant(tenant));
        var products = new[] { await ProductAsync(tenant, one), await ProductAsync(tenant, two) }.OrderBy(p => p.Id.Value).ToArray();
        var bad = products[0].Image!.Value;
        var store = Substitute.For<IMediaStore>();
        store.GetAsync(Arg.Any<MediaRef>(), Arg.Any<MediaVariant>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<MediaRef>() == bad
                ? throw new IOException("unreadable")
                : _store.GetAsync(call.Arg<MediaRef>(), call.Arg<MediaVariant>(), CancellationToken.None));

        await RunAsync(store);

        Assert.Equal(bad, await ImageOfAsync(products[0]));
        Assert.Equal(MediaRef.From("u" + products[1].Image!.Value.Key[1..]), await ImageOfAsync(products[1]));
    }

    [Fact]
    public async Task AnotherSpacesPrivateFile_IsNeverPublished()
    {
        var foreign = await StoredAsync(MediaScope.ForTenant(TenantId.New()));
        var product = await ProductAsync(TenantId.New(), foreign);

        await RunAsync();

        Assert.Equal(foreign, await ImageOfAsync(product));
        Assert.Null(await _store.GetAsync(MediaRef.From("u" + foreign.Key[1..]), MediaVariant.Original));
    }

    [Fact]
    public async Task ANewPhotoOfATeacherWithoutAnAccount_IsPublicFromTheStart()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IMediaStore>(_store);
        services.AddSingleton<IMediaVariantGenerator, SkiaMediaVariantGenerator>();
        services.AddSingleton(new MediaUploadPolicy());
        services.AddScoped<MediaUploadService>();
        await using var provider = services.BuildServiceProvider();
        var tenant = TenantId.New();

        var url = await new StudioInstructorClient(provider.GetRequiredService<IServiceScopeFactory>())
            .UploadInstructorAvatarAsync(tenant.Value, "image/png", new MemoryStream([1, 2, 3]), CancellationToken.None);

        Assert.True(MediaScope.TryFromKey(url["/media/".Length..], out var scope));
        Assert.Equal(MediaScope.ForPublicTenant(tenant), scope);
    }
}
