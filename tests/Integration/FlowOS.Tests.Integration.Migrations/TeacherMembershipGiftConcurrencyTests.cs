// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #12603 (review of #12872) — what only a real server proves: the xmin token refuses the second writer of a teacher's gift, so two presses of «Активувати» leave one membership.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TeacherMembershipGiftConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_teacher_gift_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheSecondActivationOfOneGift_IsRefused_AndStoresNoMembership()
    {
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
        plan.SetGiftOffer(6, Now);
        var order = plan.OrderGift(PlatformActorId.New(), "Марія", null, Now);
        var code = GiftCode.New();
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.AddRange(plan, order, order.ConfirmPayment(TeacherSalePaymentMethod.Cash, code, Now, TimeZoneInfo.Utc));
            await ctx.SaveChangesAsync();
        }

        await using var first = new MembershipsDbContext(Options());
        await using var second = new MembershipsDbContext(Options());
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var seenByFirst = await new TeacherMembershipRepository(first).FindGiftByCodeAsync(code, default);
        var seenBySecond = await new TeacherMembershipRepository(second).FindGiftByCodeAsync(code, default);

        foreach (var (ctx, gift) in new[] { (first, seenByFirst!), (second, seenBySecond!) })
        {
            var membership = order.CreateMembership(PlatformActorId.New(), today, Now);
            ctx.Add(membership);
            gift.Activate(membership.StudentId, membership.Id, Now);
        }

        Assert.True(await new TeacherMembershipRepository(first).TrySaveConcurrentlyAsync(seenByFirst!, default));
        Assert.False(await new TeacherMembershipRepository(second).TrySaveConcurrentlyAsync(seenBySecond!, default));

        await using var check = new MembershipsDbContext(Options());
        Assert.Equal(1, await check.TeacherMemberships.CountAsync());
    }
}
