// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #8013 — the unique index over the live requests of one requester, hall and window, and the migration that clears the duplicates before it, on a REAL database:
// the schema is migrated to the step before the index, duplicates are written, and the index migration runs over them.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallRentalLiveWindowIndexTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string IndexMigration = "20261214090133_AddUniqueLiveHallRentalRequest";
    private const string PreviousMigration = "20261209101901_AddHallSeekNoticeWindowEnd";

    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset Window = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Asked = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_live_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private LeasingDbContext Context() => new(new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options);

    private static HallRentalRequest Pending(PlatformActorId by, DateTimeOffset start, DateTimeOffset asked) =>
        HallRentalRequest.Request(Landlord, by, Hall, start, start.AddMinutes(90), 24, asked, null, 30);

    private async Task MigrateToAsync(string migration)
    {
        await using var ctx = Context();
        await ctx.GetService<IMigrator>().MigrateAsync(migration);
    }

    private async Task InsertAsync(HallRentalRequest request)
    {
        await using var ctx = Context();
        ctx.HallRentalRequests.Add(request);
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task TheMigration_KeepsTheOldestPending_AndWithdrawsTheOtherDuplicates_OfOneWindowOnly()
    {
        await MigrateToAsync(PreviousMigration);
        var first = Pending(Teacher, Window, Asked);
        var second = Pending(Teacher, Window, Asked.AddMinutes(5));
        var third = Pending(Teacher, Window, Asked.AddMinutes(9));
        var otherWindow = Pending(Teacher, Window.AddDays(1), Asked.AddMinutes(7));
        var otherTeacher = Pending(PlatformActorId.New(), Window, Asked.AddMinutes(8));
        foreach (var r in new[] { first, second, third, otherWindow, otherTeacher })
            await InsertAsync(r);

        await MigrateToAsync(IndexMigration);

        await using var ctx = Context();
        var all = await ctx.HallRentalRequests.AsNoTracking().ToDictionaryAsync(r => r.Id.Value);
        Assert.Equal(HallRentalStatus.Pending, all[first.Id.Value].Status);
        Assert.Equal(HallRentalStatus.Cancelled, all[second.Id.Value].Status);
        Assert.Equal(HallRentalStatus.Cancelled, all[third.Id.Value].Status);
        Assert.Equal(RentalParty.Requester, all[second.Id.Value].CancelledBy);
        Assert.Equal("hall_rental.duplicate_request", all[second.Id.Value].ReasonCode);
        Assert.Equal(HallRentalStatus.Pending, all[otherWindow.Id.Value].Status);
        Assert.Equal(HallRentalStatus.Pending, all[otherTeacher.Id.Value].Status);
    }

    [Fact]
    public async Task TheMigration_KeepsTheConfirmedOne_NotTheOlderPending()
    {
        await MigrateToAsync(PreviousMigration);
        var older = Pending(Teacher, Window, Asked);
        var confirmed = Pending(Teacher, Window, Asked.AddMinutes(5));
        confirmed.Confirm(60_000, HostLeaseId.New(), Asked.AddMinutes(6));
        await InsertAsync(older);
        await InsertAsync(confirmed);

        await MigrateToAsync(IndexMigration);

        await using var ctx = Context();
        var all = await ctx.HallRentalRequests.AsNoTracking().ToDictionaryAsync(r => r.Id.Value);
        Assert.Equal(HallRentalStatus.Confirmed, all[confirmed.Id.Value].Status);
        Assert.Equal(HallRentalStatus.Cancelled, all[older.Id.Value].Status);
    }

    [Fact]
    public async Task AfterTheMigration_ASecondLiveRequestForTheSameWindow_IsRefusedByTheDatabase()
    {
        await MigrateToAsync(IndexMigration);
        await InsertAsync(Pending(Teacher, Window, Asked));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(Pending(Teacher, Window, Asked.AddMinutes(1))));

        Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        Assert.Contains("ux_hall_rental_requests_live_window", ex.InnerException.Message);
    }

    [Fact]
    public async Task AfterTheMigration_AWithdrawnRequest_DoesNotBlockAskingAgain()
    {
        await MigrateToAsync(IndexMigration);
        var withdrawn = Pending(Teacher, Window, Asked);
        withdrawn.Cancel(RentalParty.Requester, "hall_rental.withdrawn", Asked.AddMinutes(2));
        await InsertAsync(withdrawn);

        await InsertAsync(Pending(Teacher, Window, Asked.AddMinutes(3)));

        await using var ctx = Context();
        Assert.Equal(2, await ctx.HallRentalRequests.CountAsync());
    }
}
