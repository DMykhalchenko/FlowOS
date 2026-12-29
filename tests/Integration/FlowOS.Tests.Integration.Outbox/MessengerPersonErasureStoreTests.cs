// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #13761 — a deleted account keeps nothing Meta gave about the person. On a real PostgreSQL, where ExecuteDelete runs.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MessengerPersonErasureStoreTests(OutboxFixture fixture) : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly MetaPageId Page = new("erasure-page");

    private MessengerDbContext Db() =>
        new(new DbContextOptionsBuilder<MessengerDbContext>().UseNpgsql(fixture.ConnectionString).Options);

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private static object[] EverythingOf(PlatformActorId person)
    {
        var live = PlatformMessengerBinding.Issue(person, MessengerSurface.Facebook, Page, PlatformMessengerBinding.NewCode(), Now);
        live.Activate(Page, Unique("psid"), "Olena K", "uk", Now);
        var revoked = PlatformMessengerBinding.Issue(person, MessengerSurface.Instagram, Page, PlatformMessengerBinding.NewCode(), Now);
        revoked.Activate(Page, Unique("psid"), null, null, Now);
        revoked.Revoke("person_disconnected", Now);
        var space = MessengerIdentityBinding.CreatePending(TenantId.New(), Page, Unique("psid"), MessengerSurface.Facebook, "Olena K", "uk");
        space.Activate(person);
        var code = MessengerLinkCode.Issue(TenantId.New(), person, MessengerSurface.Facebook, Unique("code"), Now);
        var instagram = PractitionerInstagramConnection.Connect(person, Unique("ig"), "olena.yoga", "BUSINESS", Now);
        instagram.Disconnect(Now);
        return [live, revoked, space, code, instagram];
    }

    private async Task<int> CountOfAsync(PlatformActorId person)
    {
        await using var db = Db();
        return await db.PlatformMessengerBindings.CountAsync(b => b.ActorId == person)
            + await db.MessengerIdentityBindings.CountAsync(b => b.ActorId == person)
            + await db.MessengerLinkCodes.CountAsync(c => c.ActorId == person)
            + await db.PractitionerInstagramConnections.CountAsync(c => c.ActorId == person);
    }

    [Fact]
    public async Task EveryRowOfThePerson_IsDeleted_LiveOrNot_AndNobodyElsesIsTouched()
    {
        var person = PlatformActorId.New();
        var other = PlatformActorId.New();
        await using (var db = Db())
        {
            db.AddRange(EverythingOf(person));
            db.AddRange(EverythingOf(other));
            await db.SaveChangesAsync();
        }

        Assert.Equal(5, await CountOfAsync(person));

        await using (var db = Db())
            Assert.Equal(5, await new MessengerPersonErasureStore(db).DeleteAllOfAsync(person, default));

        Assert.Equal(0, await CountOfAsync(person));
        Assert.Equal(5, await CountOfAsync(other));

        await using var again = Db();
        Assert.Equal(0, await new MessengerPersonErasureStore(again).DeleteAllOfAsync(person, default));
    }
}
