// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#9377, DEC-177 — a reordered gallery must come back from the database in the new order (the cover is the first photo).</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PractitionerGalleryOrderPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PractitionerGalleryOrderPersistenceTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReorderedGallery_IsReadBackInTheNewOrder()
    {
        var actorId = PlatformActorId.New();
        var a = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var b = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var c = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");

        await using (var db = Db())
        {
            var profile = PractitionerProfile.Create(actorId, "Olena");
            profile.AddGalleryItem(a);
            profile.AddGalleryItem(b);
            profile.AddGalleryItem(c);
            db.PractitionerProfiles.Add(profile);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            var profile = await db.PractitionerProfiles.SingleAsync(p => p.ActorId == actorId);
            profile.ReorderGallery([c, a, b]);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stored = await read.PractitionerProfiles.AsNoTracking().SingleAsync(p => p.ActorId == actorId);

        Assert.Equal([c.Key, a.Key, b.Key], stored.Gallery.Select(g => g.Key));
    }

    // DEC-424: the point is two columns with a default of 0.5 for existing rows; a legitimate 0 must be written as 0, not read as «unset» and replaced by that default.
    [Fact]
    public async Task CoverFocus_IsReadBackExactly_IncludingAZero_AndResetsWhenTheCoverChanges()
    {
        var actorId = PlatformActorId.New();
        var a = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var b = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");

        await using (var db = Db())
        {
            var profile = PractitionerProfile.Create(actorId, $"Focus {Guid.NewGuid():N}");
            profile.AddGalleryItem(a);
            profile.AddGalleryItem(b);
            profile.SetCoverFocus(CoverFocus.From(0, 0.75));
            db.PractitionerProfiles.Add(profile);
            await db.SaveChangesAsync();
        }

        await using (var read = Db())
        {
            var stored = await read.PractitionerProfiles.AsNoTracking().SingleAsync(p => p.ActorId == actorId);
            Assert.Equal(0, stored.CoverFocusX);
            Assert.Equal(0.75, stored.CoverFocusY);
        }

        await using (var db = Db())
        {
            var profile = await db.PractitionerProfiles.SingleAsync(p => p.ActorId == actorId);
            profile.ReorderGallery([b, a]);
            await db.SaveChangesAsync();
        }

        await using var after = Db();
        var reordered = await after.PractitionerProfiles.AsNoTracking().SingleAsync(p => p.ActorId == actorId);
        Assert.Equal(CoverFocus.Center, reordered.CoverFocus);
    }
}
