// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #10626 — the data three help articles are photographed on. The state «student-returning» seeds, on a real host and a real Postgres, what the help article «Коли щось чекає на вашу відповідь» walks: a confirmed booking, the studio's open proposal to move it, and the
// student's action item, made by the product's own event. A reset must give the same to the second generation, because the capture resets before it photographs.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HelpCaptureStatesTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_returning_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Release__Relationships__SeekTeacher", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-returning-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);

        _factory = new MockupsWebFactory(_connectionString);
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Seed_LeavesABookingAndAnOpenProposalToMoveIt_WithTheStudentsActionItem_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();
        await AssertAProposalWaitsForTheStudentAsync();

        var before = await SnapshotAsync();
        await SeedAsync();
        await DrainTheOutboxAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task AResetToASecondGeneration_LeavesAProposalForTheNewStudentToo()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var reset = new StandStateReset(scope.ServiceProvider, new StagingEnvironment(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<StandStateReset>.Instance);
            await reset.ResetAsync("student-returning", CancellationToken.None);
        }

        await DrainTheOutboxAsync();
        await AssertAProposalWaitsForTheStudentAsync();
    }

    // «Застосунки простору»: the overlay leaves one app the studio allowed, and running it again adds no second one.
    [Fact]
    public async Task TheHelpOverlay_InstallsOneAppInTheStudioOfTheFirstDay_Once()
    {
        for (var i = 0; i < 2; i++)
        {
            await SeedAsync(new DemoHostActivationScenario());
            await SeedAsync(new DemoHelpArticlesScenario());
            await DrainTheOutboxAsync();
        }

        Assert.Equal(1, await CountAsync(
            "developer_platform.tenant_app_installations i join platform.tenants t on t.id = i.tenant_id "
            + $"where t.slug = '{DemoHostActivationScenario.TenantSlug}' and i.revoked_at is null"));
    }

    // «Як відгукнутися, коли простір шукає викладача»: the row is there when the reset ends, with no tick of the sweep to wait for.
    [Fact]
    public async Task TheHelpOverlay_LeavesTheTeacherOfTheFirstDay_TheRequestOfTheOtherSpace()
    {
        await SeedAsync(new DemoCollaborationScenario());
        await SeedAsync(new DemoHostActivationScenario());
        await DrainTheOutboxAsync();
        await SeedAsync(new DemoHelpArticlesScenario());

        await using var scope = _factory.Services.CreateAsyncScope();
        var teacher = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(DemoHostActivationScenario.HostEmail);
        Assert.Equal(1, await CountAsync($"notifications.action_items where type = 'TeacherSeekRequest' and recipient_ref = 'actor:{teacher!.Id}'"));
    }

    // «Як продати абонемент своєму учневі»: an abonement on sale and a sale that waits for its money.
    [Fact]
    public async Task TheTeacherOfTheRegularCycle_HasAnAbonementOnSale_AndASaleThatWaits()
    {
        await SeedAsync(new DemoTeacherRegularCycleScenario());

        await using var scope = _factory.Services.CreateAsyncScope();
        var teacher = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(DemoTeacherRegularCycleScenario.TeacherEmail);
        var repository = scope.ServiceProvider.GetRequiredService<ITeacherMembershipRepository>();
        var actor = new PlatformActorId(teacher!.Id);
        Assert.Equal(DemoTeacherRegularCycleScenario.OwnAbonementName, Assert.Single(await repository.GetPlansAsync(actor, CancellationToken.None)).Name);
        Assert.Single(await repository.GetAwaitingSalesAsync(actor, CancellationToken.None));
    }

    private async Task AssertAProposalWaitsForTheStudentAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var student = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(DemoStudentReturningScenario.StudentEmail);
        Assert.NotNull(student);
        // An account with an unconfirmed phone is held on «Безпека» and never reaches the page the article walks.
        Assert.True(student.PhoneNumberConfirmed);

        var studio = $"join platform.tenants t on t.id = b.tenant_id where t.slug = '{DemoStudentReturningScenario.TenantSlug}'";
        Assert.Equal(1, await CountAsync($"booking.bookings b {studio} and b.transfer_from_booking_id is null and b.status = {(int)BookingStatus.Confirmed}"));
        Assert.Equal(1, await CountAsync($"booking.bookings b {studio} and b.transfer_answer_actor_id = '{student.Id}' and b.status = {(int)BookingStatus.Requested} and b.invite_expires_at_utc > now()"));
        Assert.Equal(1, await CountAsync(
            $"notifications.action_items a join booking.bookings b on b.id = a.subject_id {studio} and b.transfer_answer_actor_id = '{student.Id}' and a.status = 0"));
    }

    private sealed class StagingEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Staging";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    // The host runs the real OutboxDrainWorker, which claims rows FOR UPDATE SKIP LOCKED: a drain made here can find the batch held by the worker and take nothing. So the test drains and then WAITS for the
    // delivery to show — the order the handler makes — instead of reading the table at the instant of its own drain.
    private async Task DrainTheOutboxAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            await using (var scope = _factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDrainer>().DrainAsync(100, CancellationToken.None);

            if (await CountAsync("flowos.outbox_messages where handled_at_utc is null and attempts < 5") == 0)
                return;
            await Task.Delay(500);
        }
    }

    private Task SeedAsync() => SeedAsync(new DemoStudentReturningScenario());

    private async Task SeedAsync(ISeedScenario scenario)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scenario.SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "booking.bookings", "scheduling.schedule_slots", "notifications.action_items", "crm.clients"];
        var counts = new List<string>();
        foreach (var table in tables)
            counts.Add($"{table}={await CountAsync(table)}");
        return string.Join(';', counts);
    }

    private async Task<long> CountAsync(string fromClause)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"select count(*) from {fromClause}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
