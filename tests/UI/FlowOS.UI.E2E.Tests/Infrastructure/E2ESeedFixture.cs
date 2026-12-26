using Bogus;
using Npgsql;

namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// xUnit class fixture that seeds deterministic test data into the running app's database.
///
/// Requires <c>FLOWOS_E2E_DB_CONNECTION_STRING</c> — when absent the fixture is a no-op and
/// <see cref="Data"/> returns <see cref="E2ESeedData.Empty"/>. Tests must guard with
/// <c>Assert.SkipUnless(SeedFixture.Data.IsAvailable, E2ESeedFixture.UnavailableReason)</c> — never
/// with a bare early return, which xUnit reports as a PASS (#3390).
///
/// Requires <c>FLOWOS_E2E_EMAIL</c> to locate the tenant owned by the E2E admin account.
/// All generated data is scoped to that tenant and cleaned up in <see cref="DisposeAsync"/>.
///
/// Fixed Bogus seed (1337) → identical data on every run.
/// </summary>
public sealed class E2ESeedFixture : IAsyncLifetime
{
    private const int BogusFixedSeed = 1337;

    public const string UnavailableReason =
        "Seeded data is unavailable — set FLOWOS_E2E_DB_CONNECTION_STRING (and FLOWOS_E2E_EMAIL, " +
        "whose tenant the seed is scoped to) so this test has the rows it asserts on.";

    private static readonly string? ConnectionString =
        Environment.GetEnvironmentVariable("FLOWOS_E2E_DB_CONNECTION_STRING");
    private static readonly string? AdminEmail =
        Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");

    private readonly List<Guid> _insertedClientIds = [];
    private Guid _insertedInstructorId;
    private readonly List<Guid> _insertedSlotIds = [];

    public E2ESeedData Data { get; private set; } = E2ESeedData.Empty;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString) || string.IsNullOrWhiteSpace(AdminEmail))
            return;

        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();

        var tenantId = await ResolveTenantIdAsync(conn, AdminEmail);
        if (tenantId == Guid.Empty)
            return;

        var faker = new Faker("uk") { Random = new Randomizer(BogusFixedSeed) };
        var clients = await InsertClientsAsync(conn, tenantId, faker);
        var (instructorId, instructorName) = await InsertInstructorAsync(conn, tenantId, faker);
        var slots = await InsertSlotsAsync(conn, tenantId, faker, instructorId);

        _insertedInstructorId = instructorId;

        Data = new E2ESeedData
        {
            IsAvailable = true,
            TenantId = tenantId,
            Clients = clients,
            InstructorId = instructorId,
            InstructorName = instructorName,
            Slots = slots,
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
            return;

        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();

        if (_insertedSlotIds.Count > 0)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM scheduling.schedule_slots WHERE id = ANY(@ids)";
            cmd.Parameters.AddWithValue("ids", _insertedSlotIds.ToArray());
            await cmd.ExecuteNonQueryAsync();
        }

        if (_insertedInstructorId != Guid.Empty)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM scheduling.studio_instructors WHERE id = @id";
            cmd.Parameters.AddWithValue("id", _insertedInstructorId);
            await cmd.ExecuteNonQueryAsync();
        }

        if (_insertedClientIds.Count > 0)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM crm.clients WHERE id = ANY(@ids)";
            cmd.Parameters.AddWithValue("ids", _insertedClientIds.ToArray());
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static async Task<Guid> ResolveTenantIdAsync(NpgsqlConnection conn, string email)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT tenant_id FROM \"AspNetUsers\" WHERE \"NormalizedEmail\" = @email LIMIT 1";
        cmd.Parameters.AddWithValue("email", email.ToUpperInvariant());

        var result = await cmd.ExecuteScalarAsync();
        return result is Guid g ? g : Guid.Empty;
    }

    private async Task<IReadOnlyList<SeedClient>> InsertClientsAsync(
        NpgsqlConnection conn, Guid tenantId, Faker faker)
    {
        var clients = new List<SeedClient>();

        for (var i = 0; i < 10; i++)
        {
            var id = Guid.NewGuid();
            var firstName = faker.Name.FirstName();
            var lastName = faker.Name.LastName();
            // Use a domain that won't collide with real registrations
            var email = $"e2e.{id.ToString("N")[..8]}@seed.test";

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO crm.clients (id, tenant_id, first_name, last_name, email, phone, status)
                VALUES (@id, @tenantId, @firstName, @lastName, @email, NULL, 0)
                ON CONFLICT DO NOTHING
                """;
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tenantId", tenantId);
            cmd.Parameters.AddWithValue("firstName", firstName);
            cmd.Parameters.AddWithValue("lastName", lastName);
            cmd.Parameters.AddWithValue("email", email);

            var affected = await cmd.ExecuteNonQueryAsync();
            if (affected > 0)
            {
                _insertedClientIds.Add(id);
                clients.Add(new SeedClient(id, firstName, lastName, email));
            }
        }

        return clients;
    }

    private async Task<(Guid Id, string Name)> InsertInstructorAsync(
        NpgsqlConnection conn, Guid tenantId, Faker faker)
    {
        var id = Guid.NewGuid();
        var name = faker.Name.FullName();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO scheduling.studio_instructors (id, tenant_id, display_name, linked_actor_id)
            VALUES (@id, @tenantId, @name, NULL)
            ON CONFLICT DO NOTHING
            """;
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.AddWithValue("name", name);

        await cmd.ExecuteNonQueryAsync();
        return (id, name);
    }

    private async Task<IReadOnlyList<SeedSlot>> InsertSlotsAsync(
        NpgsqlConnection conn, Guid tenantId, Faker faker, Guid instructorId)
    {
        var slots = new List<SeedSlot>();
        var baseDate = DateTimeOffset.UtcNow.Date;

        for (var i = 1; i <= 5; i++)
        {
            var id = Guid.NewGuid();
            var startUtc = new DateTimeOffset(baseDate.AddDays(i * 7), TimeSpan.Zero).AddHours(10);
            var endUtc = startUtc.AddMinutes(90);
            var title = faker.Lorem.Sentence(3).TrimEnd('.');

            await using var cmd = conn.CreateCommand();
            // #4543 — owner_id/owner_kind are named explicitly because they land NOT NULL with NO column
            // default, deliberately: a default would be a value meaning "nobody owns this", which is the
            // state the migration exists to eliminate. This insert leans on DB defaults for the other
            // columns it omits, so the two are easy to overlook — and the E2E suite runs in no PR gate,
            // so the failure would only surface as a dead scheduled staging run in fixture setup.
            cmd.CommandText = """
                INSERT INTO scheduling.schedule_slots
                    (id, tenant_id, title, capacity, status, start_utc, end_utc, instructor_id, recurrence_group_id,
                     owner_id, owner_kind, organizer_id, organizer_kind, payment_timing, trial_kind)
                VALUES (@id, @tenantId, @title, 15, 1, @start, @end, @instructorId, NULL,
                        @tenantId, 'Studio', @tenantId, 'OwnSpace', 'OnSite', 'None')
                ON CONFLICT DO NOTHING
                """;
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tenantId", tenantId);
            cmd.Parameters.AddWithValue("title", title);
            cmd.Parameters.AddWithValue("start", startUtc);
            cmd.Parameters.AddWithValue("end", endUtc);
            cmd.Parameters.AddWithValue("instructorId", instructorId);

            var affected = await cmd.ExecuteNonQueryAsync();
            if (affected > 0)
            {
                _insertedSlotIds.Add(id);
                slots.Add(new SeedSlot(id, title, startUtc));
            }
        }

        return slots;
    }
}
