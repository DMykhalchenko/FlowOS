// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 5 (D4a, D9) — the state «student-payments» seeds, on a real host and a real Postgres, the three things the payments page of a student shows: a shop order paid in cash, one paid and given back,
// and a booked class nobody has paid. The orders and payments are the product's own, so the test drains the outbox like the worker does and then reads the rows. Run twice, the second run changes nothing.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StudentPaymentsScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_pays_seed_" + Guid.NewGuid().ToString("N");
    // Long enough for the stand door (VerificationStandSession.MinSecretLength); the scenario derives the personal link of its unpaid booking from it.
    private const string StandSecret = "stand-secret-for-the-payments-scenario-test-0123456789";

    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-pays-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);
        SetEnvironment("VerificationStand__Secret", StandSecret);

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
    public async Task Seed_LeavesOnePaidAndOneRefundedPayment_AndAnUnpaidClassOrder_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();

        const string slug = DemoStudentPaymentsScenario.TenantSlug;
        // The paid order (Accepted = 5) and the paid-and-given-back one (Refunded = 4).
        Assert.Equal(1, await CountAsync(
            "payments.payments p join platform.tenants t on t.id = p.tenant_id "
            + $"where t.slug = '{slug}' and p.status = 5"));
        Assert.Equal(1, await CountAsync(
            "payments.payments p join platform.tenants t on t.id = p.tenant_id "
            + $"where t.slug = '{slug}' and p.status = 4"));

        // The debt: the booked class's order for its price, with a deadline, and no payment on it.
        Assert.Equal(1, await CountAsync(
            "payments.orders o join platform.tenants t on t.id = o.tenant_id "
            + $"where t.slug = '{slug}' and o.amount_due_kopecks = {DemoStudentPaymentsScenario.ClassPriceKopecks} and o.pay_by_utc is not null and o.pay_by_utc > now()"));

        // The booking of the debt holds the personal link the stand derives, so the help capture can open `/b/{token}` without the database ever carrying the token.
        var expectedHash = FlowOS.Modules.Booking.Application.Commands.BookingPersonalLink.Hash(StandBookingLink.Token(StandSecret, slug));
        Assert.Equal(1, await CountAsync(
            "booking.bookings b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{slug}' and b.personal_link_hash = '{expectedHash}'"));

        // One membership kind sold as a gift: what the help article «Як подарувати абонемент» opens.
        Assert.Equal(1, await CountAsync(
            "memberships.membership_plans m join platform.tenants t on t.id = m.tenant_id "
            + $"where t.slug = '{slug}' and m.gift_valid_months = 6 and m.price_kopecks = {DemoStudentPaymentsScenario.GiftPlanPriceKopecks}"));

        // Without a sandbox pair in the stand's settings the rail is the placeholder: connected, but it cannot charge.
        Assert.Equal((true, true), await RailAsync());

        // The help article «Хто бачить ваш телефон і пошту» walks this student's «Безпека» (#11636).
        await AssertTheStudentHasContactsToShowAsync();

        var before = await SnapshotAsync();
        await SeedAsync();
        await DrainTheOutboxAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    // A reset ARCHIVES the old generation without deleting its booking, and the link hash is unique: the second generation must still take the derived link (the first reset on staging threw on this), and the archived booking
    // must give its link up (a link it was handed instead would fail for a cancelled one, #11172).
    [Fact]
    public async Task AResetToASecondGeneration_GivesTheNewBookingTheDerivedLink_AndTheArchivedOneHoldsNone()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var reset = new StandStateReset(scope.ServiceProvider, new StagingEnvironment(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<StandStateReset>.Instance);
            await reset.ResetAsync("student-payments", CancellationToken.None);
        }

        await DrainTheOutboxAsync();

        // The new generation's student, too: a reset runs only the state's own scenario, so nothing else confirms their phone (#11636).
        await AssertTheStudentHasContactsToShowAsync();

        var derived = FlowOS.Modules.Booking.Application.Commands.BookingPersonalLink.Hash(StandBookingLink.Token(StandSecret, DemoStudentPaymentsScenario.TenantSlug));
        Assert.Equal(1, await CountAsync($"booking.bookings where personal_link_hash = '{derived}'"));
        Assert.Equal(1, await CountAsync("booking.bookings where personal_link_hash is not null"));
        Assert.Equal(1, await CountAsync(
            "booking.bookings b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{DemoStudentPaymentsScenario.TenantSlug}' and b.personal_link_hash = '{derived}'"));
    }

    // FlowOS#11172 — an unpaid booking of an archived generation ends up CANCELLED with time, and a cancelled booking cannot take a new link. The old step then quietly gave up: the new booking kept no link and the derived
    // token went on opening the OLD cancelled booking («Запис скасовано»), which is what the first capture against a chargeable rail photographed. The archived booking must give the hash up instead.
    [Fact]
    public async Task AResetWhoseArchivedBookingWasCancelled_StillGivesTheNewBookingTheDerivedLink()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();

        var derived = FlowOS.Modules.Booking.Application.Commands.BookingPersonalLink.Hash(StandBookingLink.Token(StandSecret, DemoStudentPaymentsScenario.TenantSlug));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Booking.Application.Queries.IBookingRepository>();
            var first = await repository.FindByPersonalLinkHashAsync(derived, CancellationToken.None);
            var now = TimeProvider.System.GetUtcNow();
            first!.Cancel(now, now.AddDays(2), TimeSpan.FromHours(2), "student_cancelled");
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await DrainTheOutboxAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var reset = new StandStateReset(scope.ServiceProvider, new StagingEnvironment(), TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<StandStateReset>.Instance);
            await reset.ResetAsync("student-payments", CancellationToken.None);
        }

        await DrainTheOutboxAsync();

        Assert.Equal(1, await CountAsync(
            "booking.bookings b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{DemoStudentPaymentsScenario.TenantSlug}' and b.personal_link_hash = '{derived}'"));
        Assert.Equal(1, await CountAsync("booking.bookings where personal_link_hash is not null"));
    }

    private sealed class StagingEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Staging";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    // The studio's LiqPay connection as the app reads it: the flags only, never a key. Without a sandbox pair in the stand's settings the rail is the declared placeholder and cannot charge.
    private async Task<(bool Connected, bool IsPlaceholder)> RailAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>()
            .FindBySlugAsync(DemoStudentPaymentsScenario.TenantSlug, CancellationToken.None);
        var connections = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Payments.Application.Queries.GetPaymentProviderConnectionsQueryHandler>()
            .HandleAsync(new FlowOS.Modules.Payments.Application.Queries.GetPaymentProviderConnectionsQuery(FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner.Studio(tenant!.Id)), CancellationToken.None);
        var rail = Assert.Single(connections);
        return (rail.Status == "Connected", rail.IsDemoPlaceholder);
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

    // «Безпека» draws the sharing switches only for a student profile and a value to share, and an account with an unconfirmed phone is held there.
    private async Task AssertTheStudentHasContactsToShowAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var student = await users.FindByEmailAsync(DemoStudentPaymentsScenario.StudentEmail);
        Assert.NotNull(student);
        Assert.True(student.PhoneNumberConfirmed);
        Assert.NotEmpty(student.PhoneNumber!);
        var profile = await scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>()
            .FindByActorAsync(new PlatformActorId(student.Id), CancellationToken.None);
        Assert.NotNull(profile);
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoStudentPaymentsScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "booking.bookings", "payments.orders", "payments.payments", "crm.clients"];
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
