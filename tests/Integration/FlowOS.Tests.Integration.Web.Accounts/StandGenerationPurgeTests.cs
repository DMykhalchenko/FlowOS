// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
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

    // #12864 — a studio's client linked to a purged account kept pointing at an actor that no longer exists, and that link refuses the same e-mail under a new account (#12862). The client stays; the link goes.
    // The control is the same studio's client linked to a LIVE account, which must keep its link.
    [Fact]
    public async Task PurgingAnAccount_ReleasesTheClientsLinkedToIt_AndKeepsTheRest()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var crm = sp.GetRequiredService<CrmDbContext>();
        var studio = TenantId.New();

        var (_, oldUser) = await AddAsync(sp, "old-" + suffix, "+380991120011", $"old.{suffix}@demo.flowos.ua");
        await Reset(sp).ArchiveAsync(StateOf("old-" + suffix, $"old.{suffix}@demo.flowos.ua"), OldGeneration, CancellationToken.None);
        var (_, liveUser) = await AddAsync(sp, "live-" + suffix, "+380991120012", $"live.{suffix}@demo.flowos.ua");
        var linkedToPurged = Client.CreateLinked(studio, new PlatformActorId(oldUser.Id), $"person.{suffix}@example.com");
        var linkedToLive = Client.CreateLinked(studio, new PlatformActorId(liveUser.Id), $"other.{suffix}@example.com");
        crm.Clients.AddRange(linkedToPurged, linkedToLive);
        await crm.SaveChangesAsync();
        Assert.Equal(oldUser.Id, (await crm.Clients.AsNoTracking().SingleAsync(c => c.Id == linkedToPurged.Id)).LinkedActorId!.Value.Value);

        await Purge(sp).PurgeAsync(CancellationToken.None);

        Assert.Null(await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(oldUser.Id.ToString()));
        Assert.Null((await crm.Clients.AsNoTracking().SingleAsync(c => c.Id == linkedToPurged.Id)).LinkedActorId);
        Assert.Equal(liveUser.Id, (await crm.Clients.AsNoTracking().SingleAsync(c => c.Id == linkedToLive.Id)).LinkedActorId!.Value.Value);
    }

    // #12864 — the worker used to erase only on a Sunday 03:00–04:00 UTC tick and remember the day in memory, so a host that restarts on every merge never got there. It now asks at start: a NEW instance, as after a
    // restart, finds a generation that is already old enough and erases it, whatever day or hour it is, and a second new instance does the same for the next one.
    [Fact]
    public async Task AFreshlyStartedWorker_ErasesWhatIsDue_AfterEveryRestart()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var first = Unique();
        var second = Unique();
        var (_, firstUser) = await AddAsync(sp, "old-" + first, "+380991120021", $"old.{first}@demo.flowos.ua");
        await Reset(sp).ArchiveAsync(StateOf("old-" + first, $"old.{first}@demo.flowos.ua"), OldGeneration, CancellationToken.None);

        await RunWorkerOnceAsync(() => IsGoneAsync(firstUser.Id));

        var (_, secondUser) = await AddAsync(sp, "old-" + second, "+380991120022", $"old.{second}@demo.flowos.ua");
        await Reset(sp).ArchiveAsync(StateOf("old-" + second, $"old.{second}@demo.flowos.ua"), OldGeneration, CancellationToken.None);
        Assert.NotNull(await users.FindByIdAsync(secondUser.Id.ToString()));

        await RunWorkerOnceAsync(() => IsGoneAsync(secondUser.Id));
    }

    // A fresh scope per read: the test's own scope tracks the user, and a find by key answers from the tracker without asking the database.
    private async Task<bool> IsGoneAsync(Guid userId)
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(userId.ToString()) is null;
    }

    private async Task RunWorkerOnceAsync(Func<Task<bool>> erased)
    {
        var heartbeat = new FlowOS.BuildingBlocks.Infrastructure.Workers.WorkerHeartbeatContext(
            new NoOpHeartbeatRegistry(),
            [new FlowOS.BuildingBlocks.Infrastructure.Workers.WorkerHeartbeatRegistration(
                typeof(StandGenerationPurgeService), "stand-generation-purge", StandGenerationPurgeService.CheckInterval, TimeSpan.FromHours(3))]);
        var worker = new StandGenerationPurgeService(
            heartbeat, _world.Provider.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new FlowOS.Web.Account.VerificationStandOptions { Enabled = true }),
            new Env("Staging"), NullLogger<StandGenerationPurgeService>.Instance);

        await worker.StartAsync(CancellationToken.None);
        try
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (!await erased() && waited.Elapsed < TimeSpan.FromSeconds(30))
                await Task.Delay(100);
            Assert.True(await erased(), "the worker did not erase the due generation within 30 s of starting");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    private sealed class NoOpHeartbeatRegistry : FlowOS.BuildingBlocks.Infrastructure.Workers.IWorkerHeartbeatRegistry
    {
        public void Start(FlowOS.BuildingBlocks.Infrastructure.Workers.WorkerHeartbeatRegistration registration) { }
        public void RecordSuccess(string name) { }
        public void RecordFailure(string name, string error) { }
        public FlowOS.BuildingBlocks.Infrastructure.Workers.WorkerHeartbeat? Get(string name) => null;
        public IReadOnlyList<FlowOS.BuildingBlocks.Infrastructure.Workers.WorkerHeartbeat> Snapshot() => [];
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
