// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#12080 (owner, 04.12) — a deleted account's profile frees its address under the real unique index, and its tombstone address and erased fields are what the database keeps.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PractitionerProfileErasurePersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public PractitionerProfileErasurePersistenceTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task AnErasedProfilesAddress_IsTakenByANewProfile()
    {
        var gone = PlatformActorId.New();
        var name = $"Erased {Guid.NewGuid():N}";
        PractitionerSlug address;

        await using (var db = Db())
        {
            var profile = PractitionerProfile.Create(gone, name);
            profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));
            address = profile.Slug;
            db.PractitionerProfiles.Add(profile);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            var profile = await db.PractitionerProfiles.SingleAsync(p => p.ActorId == gone);
            profile.EraseForAccountDeletion(Now);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            var newcomer = PractitionerProfile.Create(PlatformActorId.New(), name);
            Assert.Equal(address, newcomer.Slug);
            db.PractitionerProfiles.Add(newcomer);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stored = await read.PractitionerProfiles.AsNoTracking().SingleAsync(p => p.ActorId == gone);
        Assert.True(stored.IsErased);
        Assert.Equal((PractitionerProfile.ErasedDisplayName, 0), (stored.DisplayName, stored.Gallery.Count));
        Assert.StartsWith("deleted-", stored.Slug.Value, StringComparison.Ordinal);
    }
}
