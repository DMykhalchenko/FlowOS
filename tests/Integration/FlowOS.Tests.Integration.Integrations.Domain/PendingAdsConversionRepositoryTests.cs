// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>#13976 — waiting conversions against a real database: recorded once, read for every owner, deleted for one.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class PendingAdsConversionRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_ads_pending_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IntegrationsDbContext Db() => new(new DbContextOptionsBuilder<IntegrationsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task RecordAsync(PendingAdsConversion conversion)
    {
        await using var db = Db();
        await new PendingAdsConversionRepository(db).RecordAsync(conversion, default);
    }

    private async Task<IReadOnlyList<PendingAdsConversion>> ListAsync()
    {
        await using var db = Db();
        return await new PendingAdsConversionRepository(db).ListAsync(default);
    }

    [Fact]
    public async Task OneBooking_IsRecordedOnce_AndKeepsItsFirstEventId()
    {
        var (space, booking) = (TenantId.New(), Guid.NewGuid());
        var first = SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, booking, Now);

        // One context for both: after the refused insert the same unit of work must still be usable.
        await using (var db = Db())
        {
            var repository = new PendingAdsConversionRepository(db);
            await repository.RecordAsync(first, default);
            await repository.RecordAsync(SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, booking, Now), default);
            await repository.RecordAsync(SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, Guid.NewGuid(), Now.AddMinutes(1)), default);
        }

        var rows = await ListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(first.Id, rows[0].Id);
        Assert.Equal(AdsConversionKind.Booking, rows[0].Kind);
    }

    [Fact]
    public async Task SwitchedOff_OnlyThisBrowsersRowsOfThisOwnerAreDeleted()
    {
        var (space, other, teacher) = (TenantId.New(), TenantId.New(), PlatformActorId.New());
        var (visitor, stranger) = (Guid.NewGuid(), Guid.NewGuid());
        await RecordAsync(SpacePendingAdsConversion.Of(space, visitor, AdsConversionKind.Booking, Guid.NewGuid(), Now));
        await RecordAsync(SpacePendingAdsConversion.Of(space, stranger, AdsConversionKind.Booking, Guid.NewGuid(), Now));
        await RecordAsync(SpacePendingAdsConversion.Of(other, visitor, AdsConversionKind.Booking, Guid.NewGuid(), Now));
        await RecordAsync(TeacherPendingAdsConversion.Of(teacher, visitor, AdsConversionKind.Booking, Guid.NewGuid(), Now));

        await using (var db = Db())
        {
            await new PendingAdsConversionRepository(db).DeleteForVisitorAsync(new AdsRecipient.Space(space), visitor, default);
            await new PendingAdsConversionRepository(db).DeleteForVisitorAsync(new AdsRecipient.Teacher(teacher), visitor, default);
        }

        var left = (await ListAsync()).Cast<SpacePendingAdsConversion>().Select(r => (r.TenantId, r.VisitorKey)).ToHashSet();
        Assert.Equal([(space, stranger), (other, visitor)], left);
    }

    [Fact]
    public async Task AVisitorsOtherRow_IsSeenOnlyUnderItsOwnOwner()
    {
        var visitor = Guid.NewGuid();
        var (space, other) = (TenantId.New(), TenantId.New());
        var teacher = PlatformActorId.New();
        await RecordAsync(SpacePendingAdsConversion.Of(space, visitor, AdsConversionKind.MembershipPurchase, Guid.NewGuid(), Now));

        await using var db = Db();
        var repository = new PendingAdsConversionRepository(db);
        Assert.True(await repository.AnyForVisitorAsync(new AdsRecipient.Space(space), visitor, default));
        Assert.False(await repository.AnyForVisitorAsync(new AdsRecipient.Space(other), visitor, default));
        Assert.False(await repository.AnyForVisitorAsync(new AdsRecipient.Teacher(teacher), visitor, default));
        Assert.False(await repository.AnyForVisitorAsync(new AdsRecipient.Space(space), Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Deletions_TakeExactlyWhatTheyName()
    {
        var (erased, stays) = (PlatformActorId.New(), PlatformActorId.New());
        var space = TenantId.New();
        var sent = SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, Guid.NewGuid(), Now);
        await RecordAsync(sent);
        await RecordAsync(SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, Guid.NewGuid(), Now.AddDays(-7)));
        await RecordAsync(SpacePendingAdsConversion.Of(space, Guid.NewGuid(), AdsConversionKind.Booking, Guid.NewGuid(), Now.AddDays(-6)));
        await RecordAsync(TeacherPendingAdsConversion.Of(erased, Guid.NewGuid(), AdsConversionKind.Booking, Guid.NewGuid(), Now));
        await RecordAsync(TeacherPendingAdsConversion.Of(stays, Guid.NewGuid(), AdsConversionKind.TeacherGiftOrder, Guid.NewGuid(), Now));

        await using (var db = Db())
        {
            var repository = new PendingAdsConversionRepository(db);
            await repository.DeleteAsync(sent, default);
            await repository.DeleteAsync(sent, default);
            await repository.DeleteAllForAsync(new AdsRecipient.Teacher(erased), default);
            Assert.Equal(1, await repository.DeleteRecordedBeforeAsync(Now.AddDays(-7), default));
        }

        var rows = await ListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(Now.AddDays(-6), Assert.IsType<SpacePendingAdsConversion>(rows[0]).RecordedAt);
        Assert.Equal(stays, Assert.IsType<TeacherPendingAdsConversion>(rows[1]).ActorId);
    }
}
