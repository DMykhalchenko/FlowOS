// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #7698 — the mockups seed is the one data profile the redesign's screenshots are taken on, so the rows the
// screens need (Payments W2-10, Rent W6-04, Queue W2-08) must exist, and running the scenario again must
// change nothing (the second boot of a stand, and the second run of the C3 determinism check).
//
// The host boots with migrations applied and the scenario is then run against it directly. The environment
// variables are process-wide, so this class is its own collection and restores them on the way out.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class MockupsScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_mockups_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        // The seed uploads photos; the default media root is /var/flowos, which a test host cannot write.
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-mockups-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);

        _factory = new MockupsWebFactory(_connectionString);
        // Building the host is what migrates. The scenario is run by the test itself: SeedRunner swallows a
        // failing scenario's exception, and a swallowed failure here would read as «no rows».
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    // One fact on purpose: the boot (migrations plus the whole seed) is minutes, and xUnit builds the class again per fact.
    [Fact]
    public async Task Seed_HasThePaymentsTheRentLedgerAndTheQueueTheScreensNeed_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        // Payment.Status: Pending = 1, Refunded = 4, Accepted = 5. A shop order is a payment's subject.
        var paymentStatuses = await ColumnAsync("select status from payments.payments order by status");
        Assert.Equal([1, 4, 5], paymentStatuses);
        Assert.Equal(4, await CountAsync("shop.orders"));

        // RentChargeStatus: Due = 0, Settled = 1, Cancelled = 3 — the late cancellation is the third.
        var rentStatuses = await ColumnAsync("select status from leasing.rent_charges order by status");
        Assert.Equal([0, 1, 3], rentStatuses);

        // WaitlistStatus: Queued = 0, Promoted = 1. The queue screen is drawn on ONE class, the one the seed creates
        // for next week, so it exists on every weekday: one person who can take the freed seat, and the two behind
        // them as first and second place. The week's own full class (Wednesday 18:30) is not counted here: once its
        // start has passed the seed creates it as a past class with no queue, so a total over all classes would
        // depend on the day and the hour the test runs.
        var onQueueClass =
            "booking.waitlist_entries w join scheduling.schedule_slots s on s.id = w.slot_id "
            + $"where s.title = '{MockupsScenario.QueueClassTitle}' and w.status = ";
        Assert.Equal(1, await CountAsync(onQueueClass + "1"));
        Assert.Equal(2, await CountAsync(onQueueClass + "0"));

        // The «Умови» of the place: the mock studio declares fifteen system amenities and two own ones; the second
        // studio declares nothing, so the empty case stays drawable.
        const string byStudio =
            "from platform.place_characteristics c join platform.tenants t on t.id = c.tenant_id where t.slug = ";
        var systemAmenities = await ColumnAsync($"select jsonb_array_length(c.amenities) {byStudio}'{MockupsScenario.Slug}'");
        var ownAmenities = await ColumnAsync($"select jsonb_array_length(c.own_amenities) {byStudio}'{MockupsScenario.Slug}'");
        var emptyStudio = await ColumnAsync(
            $"select jsonb_array_length(c.amenities) + jsonb_array_length(c.own_amenities) {byStudio}'{MockupsScenario.EmptySlug}'");
        Assert.Equal([15], systemAmenities);
        Assert.Equal([2], ownAmenities);
        Assert.All(emptyStudio, declared => Assert.Equal(0, declared));

        // DEC-384 / #7345 — the class of three parts that already happened (Vinyasa 30 · Vinyasa 30 · Meditation 30), conducted through the real handlers: the occurrence remembers
        // the two DISTINCT practices, every person present is credited once per practice (so twice, not three times).
        var title = MockupsClassPartsScenario.ClassTitle;
        const string onTheClass = "join attendance.act_occurrences o on o.id = c.occurrence_ref join scheduling.schedule_slots s on s.id = o.slot_id where s.title = ";
        var partCounts = await ColumnAsync($"select jsonb_array_length(parts) from scheduling.schedule_slots where title = '{title}'");
        Assert.Equal([3], partCounts);
        Assert.Equal(1, await CountAsync(
            $"attendance.act_occurrences o join scheduling.schedule_slots s on s.id = o.slot_id where s.title = '{title}' and o.practiced_disciplines = '[\"Vinyasa\", \"Meditation\"]'::jsonb"));
        var creditsPerPerson = await ColumnAsync($"select count(*)::int from practitioner.mastery_occurrence_credits c {onTheClass}'{title}' group by c.actor_id");
        Assert.Equal(4, creditsPerPerson.Length);
        Assert.All(creditsPerPerson, credits => Assert.Equal(2, credits));
        Assert.Equal(
            2, await CountAsync($"(select distinct c.discipline_key from practitioner.mastery_occurrence_credits c {onTheClass}'{title}') k"));

        // DEC-384 item 3 — the leaders of the parts hold the window of THEIR part: one row per led part (the first roster person leads two parts, the second the last).
        var roster = await CountAsync($"scheduling.studio_instructors i join platform.tenants t on t.id = i.tenant_id where t.slug = '{MockupsScenario.Slug}'");
        Assert.Equal(
            roster >= 2 ? 3 : roster == 1 ? 2 : 0,
            await CountAsync($"scheduling.slot_leader_windows w join scheduling.schedule_slots s on s.id = w.slot_id where s.title = '{title}'"));

        var before = await SnapshotAsync();

        await SeedAsync();

        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new MockupsScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
        await new MockupsClassPartsScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables =
        [
            "platform.tenants", "payments.payments", "payments.orders", "shop.orders", "shop.products",
            "leasing.rent_charges", "leasing.host_leases", "booking.waitlist_entries", "booking.bookings",
            "scheduling.schedule_slots", "scheduling.slot_leader_windows", "attendance.act_occurrences", "practitioner.mastery_occurrence_credits",
        ];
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

    private async Task<int[]> ColumnAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<int>();
        while (await reader.ReadAsync())
            values.Add(reader.GetInt32(0));
        return [.. values];
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MockupsSeedCollection
{
    public const string Name = "mockups-seed";
}

internal sealed class MockupsWebFactory(string connectionString) : FlowOSWebFactory(connectionString)
{
    // Every module's context at the one container: the seed touches most of them, and the list of modules
    // is not this test's to keep, so every registered context is repointed.
    protected override void ConfigureContexts(IServiceCollection services)
    {
        var contexts = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
            .Select(t => t.GetGenericArguments()[0])
            .Where(t => typeof(DbContext).IsAssignableFrom(t))
            .Distinct()
            .ToList();

        var repoint = typeof(FlowOSWebFactory)
            .GetMethod(nameof(Repoint), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (var context in contexts)
            repoint.MakeGenericMethod(context).Invoke(this, [services]);
    }
}
