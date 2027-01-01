// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>
/// #13976 — the two owners of a Meta conversions connection against a real database: the migration has both tables, an owner reads back only
/// their own row (tenant isolation, and a space never reads a teacher's), and an erased teacher leaves nothing while everybody else's stays.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class AdsConversionConnectionRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_ads_conv_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
        await FlowOS.Tests.TestKit.OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IntegrationsDbContext Db() =>
        new(new DbContextOptionsBuilder<IntegrationsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options);

    private async Task ConnectAsync(AdsConversionConnection connection, string dataset)
    {
        await using var db = Db();
        var repository = new AdsConversionConnectionRepository(db);
        connection.Connect(MetaDatasetId.Parse(dataset), $"cipher-{dataset}", AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now), Now);
        repository.Add(connection);
        await repository.SaveChangesAsync(default);
    }

    [Fact]
    public async Task TheSecondOfTwoChangesAtOnce_IsALostRace_OnTheInsertAndOnTheRow()
    {
        var space = TenantId.New();
        var terms = AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now);

        await using var first = Db();
        await using var second = Db();
        foreach (var (db, cipher) in new[] { (first, "one"), (second, "two") })
        {
            var connection = SpaceAdsConversionConnection.For(space);
            connection.Connect(MetaDatasetId.Parse("111"), cipher, terms, Now);
            db.Add(connection);
        }

        Assert.True(await new AdsConversionConnectionRepository(first).TrySaveChangesAsync(default));
        Assert.False(await new AdsConversionConnectionRepository(second).TrySaveChangesAsync(default));

        await using var third = Db();
        await using var fourth = Db();
        var replaced = new AdsConversionConnectionRepository(third);
        var late = new AdsConversionConnectionRepository(fourth);
        var row = (await replaced.FindForSpaceAsync(space, default))!;
        var stale = (await late.FindForSpaceAsync(space, default))!;
        row.Connect(MetaDatasetId.Parse("222"), "three", terms, Now);
        stale.Disconnect(Now);

        Assert.True(await replaced.TrySaveChangesAsync(default));
        Assert.False(await late.TrySaveChangesAsync(default));

        await using var read = Db();
        Assert.Equal("three", (await new AdsConversionConnectionRepository(read).FindForSpaceAsync(space, default))!.AccessTokenRef);
    }

    // The sender goes over many events in one unit of work, and an owner may disconnect between two of them.
    [Fact]
    public async Task AReadSeesWhatWasDisconnectedSinceTheLastOne()
    {
        var (space, teacher) = (TenantId.New(), PlatformActorId.New());
        await ConnectAsync(SpaceAdsConversionConnection.For(space), "111");
        await ConnectAsync(TeacherAdsConversionConnection.For(teacher), "222");
        await using var sender = Db();
        var reads = new AdsConversionConnectionRepository(sender);
        Assert.Equal("111", (await reads.ReadAsync(new AdsRecipient.Space(space), default))?.DatasetId);
        Assert.Equal("222", (await reads.ReadAsync(new AdsRecipient.Teacher(teacher), default))?.DatasetId);

        await using (var settings = Db())
        {
            var repository = new AdsConversionConnectionRepository(settings);
            (await repository.FindForSpaceAsync(space, default))!.Disconnect(Now);
            (await repository.FindForTeacherAsync(teacher, default))!.Disconnect(Now);
            await repository.SaveChangesAsync(default);
        }

        Assert.Null((await reads.ReadAsync(new AdsRecipient.Space(space), default))!.AccessTokenRef);
        Assert.Null((await reads.ReadAsync(new AdsRecipient.Teacher(teacher), default))!.AccessTokenRef);
    }

    [Fact]
    public async Task TheLastEvent_MovesForwardOnly_IsTheOwnersOwn_AndStartsAgainWithAnotherDataset()
    {
        var shared = Guid.NewGuid();
        var (space, teacher) = (new AdsRecipient.Space(new TenantId(shared)), new AdsRecipient.Teacher(new PlatformActorId(shared)));
        await ConnectAsync(SpaceAdsConversionConnection.For(space.TenantId), "111");
        await ConnectAsync(TeacherAdsConversionConnection.For(teacher.ActorId), "111");
        await using var db = Db();
        var repository = new AdsConversionConnectionRepository(db);

        await repository.RecordEventAsync(space, "111", Now, default);
        await repository.RecordEventAsync(space, "111", Now.AddHours(-1), default);
        await repository.RecordEventAsync(space, "999", Now.AddHours(1), default);

        Assert.Equal(Now, (await repository.ReadAsync(space, default))!.LastEventAt);
        Assert.Null((await repository.ReadAsync(teacher, default))!.LastEventAt);

        await repository.RecordEventAsync(teacher, "111", Now, default);
        Assert.Equal(Now, (await repository.ReadAsync(teacher, default))!.LastEventAt);

        var terms = AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now);
        var row = (await repository.FindForSpaceAsync(space.TenantId, default))!;
        row.Connect(MetaDatasetId.Parse("111"), "another-token", terms, Now);
        Assert.Equal(Now, row.LastEventAt);
        row.Connect(MetaDatasetId.Parse("222"), "another-token", terms, Now);
        await repository.SaveChangesAsync(default);
        Assert.Null((await repository.ReadAsync(space, default))!.LastEventAt);
    }

    [Fact]
    public async Task EachOwnerReadsOnlyTheirOwnConnection_EvenWhenASpaceAndATeacherShareAnId()
    {
        var shared = Guid.NewGuid();
        var otherSpace = TenantId.New();
        await ConnectAsync(SpaceAdsConversionConnection.For(new TenantId(shared)), "111");
        await ConnectAsync(SpaceAdsConversionConnection.For(otherSpace), "222");
        await ConnectAsync(TeacherAdsConversionConnection.For(new PlatformActorId(shared)), "333");

        await using var read = Db();
        var repository = new AdsConversionConnectionRepository(read);

        Assert.Equal("111", (await repository.FindForSpaceAsync(new TenantId(shared), default))?.DatasetId);
        Assert.Equal("222", (await repository.FindForSpaceAsync(otherSpace, default))?.DatasetId);
        Assert.Equal("333", (await repository.FindForTeacherAsync(new PlatformActorId(shared), default))?.DatasetId);
        Assert.Null(await repository.FindForSpaceAsync(TenantId.New(), default));
        Assert.Null(await repository.FindForTeacherAsync(new PlatformActorId(otherSpace.Value), default));
    }

    [Fact]
    public async Task Connecting_WritesTheAcceptedTermsAndTheEvent_AndTheTokenIsNotInTheEvent()
    {
        var space = TenantId.New();
        await ConnectAsync(SpaceAdsConversionConnection.For(space), "444");

        await using var read = Db();
        var stored = await read.SpaceAdsConversionConnections.SingleAsync();
        Assert.Equal((1, Now, "cipher-444"), (stored.TermsVersion, stored.TermsAcceptedAt, stored.AccessTokenRef));
        var message = await read.Set<OutboxMessage>().SingleAsync();
        Assert.Equal((typeof(SpaceAdsConversionsConnected).FullName, (TenantId?)space), (message.EventType, message.TenantId));
        Assert.DoesNotContain("cipher-444", message.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErasingATeacher_RemovesTheirRowOnly_AndTheProbeSeesIt()
    {
        var erased = PlatformActorId.New();
        var stays = PlatformActorId.New();
        var space = TenantId.New();
        await ConnectAsync(TeacherAdsConversionConnection.For(erased), "1");
        await ConnectAsync(TeacherAdsConversionConnection.For(stays), "2");
        await ConnectAsync(SpaceAdsConversionConnection.For(space), "3");

        await using var db = Db();
        var probe = new TeacherAdsConversionConnectionEmptinessProbe(db);
        var erase = new EraseTeacherAdsConversionsHandler(new AdsConversionConnectionRepository(db), new AdClickPermissionRepository(db), new PendingAdsConversionRepository(db));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(erased, default));

        await erase.HandleAsync(new EraseTeacherAdsConversionsCommand(erased), default);
        await erase.HandleAsync(new EraseTeacherAdsConversionsCommand(erased), default);

        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(erased, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(stays, default));
        Assert.True(await db.SpaceAdsConversionConnections.AnyAsync(c => c.TenantId == space));
    }
}
