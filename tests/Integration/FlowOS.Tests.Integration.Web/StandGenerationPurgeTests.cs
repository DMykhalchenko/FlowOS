// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 3 (D4b) — the purge of archived generations, proved on the same real Postgres the archive is (StandStateArchiveWorld). The claim that matters is the one the owner named: nothing
// outside an archived generation older than the cutoff is touched. Each test pairs the thing that goes with the things that must stay: a fresh generation, a live studio, an account a person deleted.
public sealed class StandGenerationPurgeTests : IClassFixture<StandStateArchiveWorld>
{
    private const string Password = "Str0ng!Passw0rd#1";
    private const string OldGeneration = "20261120190000";
    private const string FreshGeneration = "20261122070000";
    private readonly StandStateArchiveWorld _world;

    public StandGenerationPurgeTests(StandStateArchiveWorld world) => _world = world;

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // 22.11 08:00 UTC: with the one-day retention the cutoff is 21.11 08:00, so the 20.11 generation is old enough and the 22.11 07:00 one is not.
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

    private static string Unique() => Guid.NewGuid().ToString("N")[..10];

    private static StandState StateOf(string slug, string email) => new("host-spike", StandRole.Host, "spike", ["demo-teacher-activation"], [slug], [email], []);

    private static StandStateReset Reset(IServiceProvider sp) => new(sp, new Env("Staging"), TimeProvider.System, NullLogger<StandStateReset>.Instance);

    private static StandGenerationPurge Purge(IServiceProvider sp, string environment = "Staging") =>
        new(sp, new Env(environment), new FixedClock(Now), NullLogger<StandGenerationPurge>.Instance);

    private static async Task<(TenantId Space, FlowOSUser User)> AddAsync(IServiceProvider sp, string slug, string phone, string email)
    {
        var id = TenantId.New();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(Tenant.Create(id, "Spike " + slug, slug), CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), id, email);
        var created = await sp.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Code)));
        return (id, user);
    }

    [Fact]
    public async Task AnOldArchivedGenerationIsErased_AFreshOneAndALiveStudioAreNot()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var platform = sp.GetRequiredService<PlatformDbContext>();

        var (oldSpace, oldUser) = await AddAsync(sp, "old-" + suffix, "+380991120001", $"old.{suffix}@demo.flowos.ua");
        await Reset(sp).ArchiveAsync(StateOf("old-" + suffix, $"old.{suffix}@demo.flowos.ua"), OldGeneration, CancellationToken.None);
        var (freshSpace, freshUser) = await AddAsync(sp, "fresh-" + suffix, "+380991120002", $"fresh.{suffix}@demo.flowos.ua");
        await Reset(sp).ArchiveAsync(StateOf("fresh-" + suffix, $"fresh.{suffix}@demo.flowos.ua"), FreshGeneration, CancellationToken.None);
        var (liveSpace, liveUser) = await AddAsync(sp, "live-" + suffix, "+380991120003", $"live.{suffix}@demo.flowos.ua");

        // The control: before the purge every one of the six rows is there, so a missing one afterwards was removed by it.
        Assert.True(await platform.Tenants.AnyAsync(t => t.Id == oldSpace));
        Assert.NotNull(await users.FindByIdAsync(oldUser.Id.ToString()));

        var result = await Purge(sp).PurgeAsync(CancellationToken.None);

        Assert.True(result.Spaces >= 1 && result.Accounts >= 1);
        Assert.False(await platform.Tenants.AnyAsync(t => t.Id == oldSpace));
        Assert.Null(await users.FindByIdAsync(oldUser.Id.ToString()));
        Assert.True(await platform.Tenants.AnyAsync(t => t.Id == freshSpace));
        Assert.NotNull(await users.FindByIdAsync(freshUser.Id.ToString()));
        Assert.True(await platform.Tenants.AnyAsync(t => t.Id == liveSpace));
        Assert.NotNull(await users.FindByEmailAsync($"live.{suffix}@demo.flowos.ua"));
        Assert.NotNull(await users.FindByIdAsync(liveUser.Id.ToString()));
    }

    [Fact]
    public async Task AnAccountAPersonDeleted_IsNotTakenForAnArchivedOne_HoweverOld()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var (_, deleted) = await AddAsync(sp, "gone-" + suffix, "+380991120004", $"gone.{suffix}@demo.flowos.ua");

        deleted.EraseForDeletion(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.True((await users.UpdateAsync(deleted)).Succeeded);
        Assert.StartsWith("released-", (await users.FindByIdAsync(deleted.Id.ToString()))!.UserName, StringComparison.Ordinal);

        await Purge(sp).PurgeAsync(CancellationToken.None);

        Assert.NotNull(await users.FindByIdAsync(deleted.Id.ToString()));
    }

    [Fact]
    public async Task ProductionIsRefusedByName_BeforeAnythingIsRead()
    {
        await using var scope = _world.Provider.CreateAsyncScope();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Purge(scope.ServiceProvider, "Production").PurgeAsync(CancellationToken.None));

        Assert.Equal("stand.forbidden_in_production", thrown.Message);
    }

    [Theory]
    [InlineData("old-20261120190000-my-studio", true)]
    [InlineData("old-20261120190000-" + "0123456789abcdef0123456789abcdef", true)]
    [InlineData("released-0123456789abcdef0123456789abcdef", false)]
    [InlineData("old-2026112019-my-studio", false)]
    [InlineData("older-20261120190000-x", false)]
    [InlineData("my-old-20261120190000-studio", false)]
    [InlineData("old-20261399190000-x", false)]
    [InlineData(null, false)]
    public void OnlyAnExactTombstoneNamesAGeneration(string? name, bool expected) =>
        Assert.Equal(expected, StandGenerationPurge.TryGeneration(name, out _));
}
