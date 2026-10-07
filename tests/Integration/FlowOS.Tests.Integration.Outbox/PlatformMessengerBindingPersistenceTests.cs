// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7121 — what only a real Postgres can say: the partial unique indexes, the string status, and
/// the emptiness probe's non-zero/zero controls. The in-memory provider ignores all three.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PlatformMessengerBindingPersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly MetaPageId Page = new("platform-page");

    private readonly OutboxFixture _db;

    public PlatformMessengerBindingPersistenceTests(OutboxFixture db) => _db = db;

    private MessengerDbContext Db() => new(new DbContextOptionsBuilder<MessengerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static PlatformMessengerBinding Active(PlatformActorId actor, MessengerSurface surface, string psid)
    {
        var binding = PlatformMessengerBinding.Issue(actor, surface, Page, PlatformMessengerBinding.NewCode(), Now);
        binding.Activate(Page, psid, null, null, Now);
        return binding;
    }

    private async Task SaveAsync(params PlatformMessengerBinding[] bindings)
    {
        await using var db = Db();
        db.PlatformMessengerBindings.AddRange(bindings);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Status_IsStoredAsTheStringName()
    {
        var binding = Active(PlatformActorId.New(), MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}");
        await SaveAsync(binding);

        await using var db = Db();
        var stored = await db.Database
            .SqlQuery<string>($"select status as \"Value\" from messenger.platform_messenger_bindings where id = {binding.Id}")
            .SingleAsync();

        Assert.Equal("Active", stored);
    }

    [Fact]
    public async Task TwoActiveBindings_ForOnePersonAndSurface_AreRefusedByTheDatabase()
    {
        var actor = PlatformActorId.New();
        await SaveAsync(Active(actor, MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}"));

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SaveAsync(Active(actor, MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}")));
    }

    [Fact]
    public async Task FacebookAndInstagram_ForOnePerson_BothMayBeActive()
    {
        var actor = PlatformActorId.New();

        await SaveAsync(
            Active(actor, MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}"),
            Active(actor, MessengerSurface.Instagram, $"igsid-{Guid.NewGuid():N}"));

        await using var db = Db();
        Assert.Equal(2, await db.PlatformMessengerBindings.CountAsync(b => b.ActorId == actor));
    }

    [Fact]
    public async Task ARevokedBinding_DoesNotBlockANewActiveOne()
    {
        var actor = PlatformActorId.New();
        var old = Active(actor, MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}");
        old.Revoke("superseded", Now);
        await SaveAsync(old);

        await SaveAsync(Active(actor, MessengerSurface.Facebook, $"psid-{Guid.NewGuid():N}"));
    }

    // One person cannot take another's PSID.
    [Fact]
    public async Task OnePsid_CannotBeActiveForTwoPeople()
    {
        var psid = $"psid-{Guid.NewGuid():N}";
        await SaveAsync(Active(PlatformActorId.New(), MessengerSurface.Facebook, psid));

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SaveAsync(Active(PlatformActorId.New(), MessengerSurface.Facebook, psid)));
    }

    [Fact]
    public async Task Probe_ReturnsNonZero_ForAnActorWithABinding_AndZeroForOneWithout()
    {
        var actor = PlatformActorId.New();
        await SaveAsync(PlatformMessengerBinding.Issue(
            actor, MessengerSurface.Facebook, Page, PlatformMessengerBinding.NewCode(), Now));

        await using var read = Db();
        var probe = new PlatformMessengerBindingEmptinessProbe(read);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(actor, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    // The repository queries the handlers lean on — against real SQL, because the in-memory provider would
    // also accept an enum compared as a string or a filter on an unmapped member.
    [Fact]
    public async Task Queries_FindTheRightRows()
    {
        var actor = PlatformActorId.New();
        var psid = $"psid-{Guid.NewGuid():N}";
        var active = Active(actor, MessengerSurface.Facebook, psid);
        var revoked = Active(actor, MessengerSurface.Instagram, $"igsid-{Guid.NewGuid():N}");
        revoked.Revoke("user", Now);
        var expired = PlatformMessengerBinding.Issue(
            actor, MessengerSurface.Instagram, Page, PlatformMessengerBinding.NewCode(), Now.AddDays(-1));
        await SaveAsync(active, revoked, expired);

        await using var db = Db();
        var repo = new PlatformMessengerBindingRepository(db);

        Assert.Equal(active.Id, (await repo.FindByCodeAsync(active.Code, default))!.Id);
        Assert.Equal(active.Id, (await repo.FindActiveByActorAsync(actor, MessengerSurface.Facebook, default))!.Id);
        Assert.Null(await repo.FindActiveByActorAsync(actor, MessengerSurface.Instagram, default));
        Assert.Equal(active.Id, (await repo.FindUsableByPsidAsync(Page, MessengerSurface.Facebook, psid, default))!.Id);
        Assert.Null(await repo.FindUsableByPsidAsync(new MetaPageId("other-page"), MessengerSurface.Facebook, psid, default));

        Assert.Equal(3, (await repo.FindAllForActorAsync(actor, default)).Count);
        var live = await repo.FindLiveForActorAsync(actor, Now, default);
        Assert.Equal([active.Id], live.Select(b => b.Id).ToArray());
    }
}
