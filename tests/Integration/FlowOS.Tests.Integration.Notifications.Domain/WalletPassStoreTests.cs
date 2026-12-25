// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #10876 — the platform store of Wallet passes: one per booking, reached by booking or serial, gone with its booking. The pass of one
// booking is never answered for another: that reference is the only boundary it has (no tenant, no actor).
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class WalletPassStoreTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"wallet_pass_store_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = Context();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private NotificationsDbContext Context() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task<WalletPass> SeedAsync(params string[] devices)
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);
        foreach (var device in devices)
            pass.RegisterDevice(device, $"push-{device}", Now);

        await using var ctx = Context();
        var repository = new WalletPassRepository(ctx);
        await repository.AddAsync(pass, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return pass;
    }

    [Fact]
    public async Task APass_ComesBackWithItsDevices_ByBookingAndBySerial()
    {
        var pass = await SeedAsync("a", "b");
        await SeedAsync("c");

        await using var ctx = Context();
        var repository = new WalletPassRepository(ctx);
        var byBooking = await repository.FindByBookingAsync(pass.BookingRef, CancellationToken.None);
        var bySerial = await repository.FindBySerialAsync(pass.Serial, CancellationToken.None);

        Assert.Equal(pass.Id, byBooking!.Id);
        Assert.Equal(pass.Id, bySerial!.Id);
        Assert.Equal(["a", "b"], byBooking.Devices.Select(d => d.DeviceLibraryId).Order());
        Assert.Null(await repository.FindByBookingAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ABooking_HasOnePass()
    {
        var pass = await SeedAsync();

        await using var ctx = Context();
        var repository = new WalletPassRepository(ctx);
        await repository.AddAsync(WalletPass.Issue(pass.BookingRef, Now), CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task RemovingForABooking_TakesThePassAndItsDevices_AndLeavesTheOthers()
    {
        var gone = await SeedAsync("a");
        var kept = await SeedAsync("b");

        await using (var ctx = Context())
        {
            var repository = new WalletPassRepository(ctx);
            await repository.RemoveForBookingAsync(gone.BookingRef, CancellationToken.None);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var check = Context();
        Assert.Equal(kept.BookingRef, (await check.WalletPasses.SingleAsync()).BookingRef);
        var devices = await check.Database
            .SqlQueryRaw<string>("select device_library_id as \"Value\" from notifications.wallet_pass_devices").ToListAsync();
        Assert.Equal(["b"], devices);
    }
}
