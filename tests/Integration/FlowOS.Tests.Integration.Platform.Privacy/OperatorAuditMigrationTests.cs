// SPDX-License-Identifier: Apache-2.0
using System.Data.Common;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5971 — the migration that folds <c>admin_audit_logs</c> into the central operator trail, run against a
/// REAL database because what it claims is data, not schema: rows carried across with their actor resolved,
/// an unresolvable actor kept as a string under the legacy sentinel, and — the point of ordering the copy
/// BEFORE the drop — no row lost. EF scaffolded the drop first; only executing the migration shows the order
/// held.
/// </summary>
/// <remarks>
/// Lives in the Platform.Privacy integration project because that is the Platform-module project that owns
/// the shared-Postgres collection; a second project would add a solution entry for one fixture.
/// </remarks>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OperatorAuditMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20260921074924_AddPlatformAdminLookupAudit";
    private const string Legacy = "00000000-0000-0000-0000-000000000000";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_audit_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    [Fact]
    public async Task ExistingRows_AreCarriedIntoTheTrail_BeforeTheOldTableIsDropped()
    {
        var studio = Guid.NewGuid();
        var operatorId = Guid.NewGuid();
        var byEmail = Guid.NewGuid();
        var byId = Guid.NewGuid();
        var unresolved = Guid.NewGuid();
        var unknownAction = Guid.NewGuid();

        await using var db = Db();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        await InsertUserAsync(connection, operatorId, "Operator@Example.test");
        await InsertLogAsync(connection, byEmail, studio, "operator@example.TEST", "Suspended", "non-payment");
        await InsertLogAsync(connection, byId, studio, operatorId.ToString(), "Activated", null);
        await InsertLogAsync(connection, unresolved, studio, "seed", "StudioSettingsUpdated", null);
        await InsertLogAsync(connection, unknownAction, studio, "operator@example.test", "SomethingElse", null);

        await migrator.MigrateAsync();

        var rows = await ReadEntriesAsync(connection);
        Assert.Equal(4, rows.Count);

        var suspended = rows[byEmail];
        Assert.Equal(operatorId, suspended.ActorId);
        Assert.Null(suspended.LegacyActor);
        Assert.Equal("platform.tenants.suspend", suspended.Action);
        Assert.Equal(studio, suspended.SubjectStudioId);
        Assert.Equal(studio, suspended.SubjectId);
        Assert.Equal("Studio", suspended.SubjectKind);
        Assert.Equal("non-payment", suspended.Reason);

        var resolvedById = rows[byId];
        Assert.Equal(operatorId, resolvedById.ActorId);
        Assert.Equal("platform.tenants.activate", resolvedById.Action);

        var seeded = rows[unresolved];
        Assert.Equal(Guid.Parse(Legacy), seeded.ActorId);
        Assert.Equal("seed", seeded.LegacyActor);
        Assert.Equal("platform.tenants.settings_update", seeded.Action);

        Assert.Equal("platform.tenants.legacy", rows[unknownAction].Action);

        await using var probe = connection.CreateCommand();
        probe.CommandText = "SELECT to_regclass('platform.admin_audit_logs')::text";
        Assert.True(await probe.ExecuteScalarAsync() is null or DBNull, "admin_audit_logs must be dropped once its rows are in the trail.");
    }

    [Fact]
    public async Task RollingBack_RestoresTheFourStudioActions_AndDropsTheTrail()
    {
        var studio = Guid.NewGuid();
        await using var db = Db();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        var logId = Guid.NewGuid();
        await InsertLogAsync(connection, logId, studio, "seed", "Deactivated", "closed");
        await migrator.MigrateAsync();

        await migrator.MigrateAsync(Before);

        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT actor, action, reason, tenant_id FROM platform.admin_audit_logs WHERE id = @id";
        AddParameter(read, "id", logId);
        await using var reader = await read.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "the row must come back to the old table");
        Assert.Equal("seed", reader.GetString(0));
        Assert.Equal("Deactivated", reader.GetString(1));
        Assert.Equal("closed", reader.GetString(2));
        Assert.Equal(studio, reader.GetGuid(3));
        await reader.CloseAsync();

        await using var probe = connection.CreateCommand();
        probe.CommandText = "SELECT to_regclass('platform.operator_audit_entries')::text";
        Assert.True(await probe.ExecuteScalarAsync() is null or DBNull);
    }

    private static async Task InsertLogAsync(
        DbConnection connection, Guid id, Guid tenant, string actor, string action, string? reason)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO platform.admin_audit_logs (id, tenant_id, actor, action, reason, occurred_at) "
            + "VALUES (@id, @tenant, @actor, @action, @reason, now())";
        AddParameter(command, "id", id);
        AddParameter(command, "tenant", tenant);
        AddParameter(command, "actor", actor);
        AddParameter(command, "action", action);
        AddParameter(command, "reason", reason);
        await command.ExecuteNonQueryAsync();
    }

    // The users table has a long tail of NOT NULL columns (Identity's, plus this app's). Rather than name them
    // and break the day one is added, fill every required column that has no default by its data type, then
    // set the two the migration actually reads.
    private static async Task InsertUserAsync(DbConnection connection, Guid id, string email)
    {
        var required = new List<(string Name, string Type)>();
        await using (var columns = connection.CreateCommand())
        {
            columns.CommandText =
                "SELECT column_name, data_type FROM information_schema.columns "
                + "WHERE table_schema = 'public' AND table_name = 'AspNetUsers' "
                + "AND is_nullable = 'NO' AND column_default IS NULL AND is_identity = 'NO'";
            await using var reader = await columns.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                required.Add((reader.GetString(0), reader.GetString(1)));
        }

        var names = string.Join(", ", required.Select(c => $"\"{c.Name}\""));
        var values = string.Join(", ", required.Select(c => c.Name switch
        {
            "Id" => "@id",
            "Email" or "UserName" => "@email",
            "NormalizedEmail" or "NormalizedUserName" => "upper(@email)",
            _ => c.Type switch
            {
                "uuid" => "gen_random_uuid()",
                "boolean" => "false",
                "integer" or "bigint" or "smallint" => "0",
                "timestamp with time zone" => "now()",
                "timestamp without time zone" => "now()",
                "jsonb" => "'{}'::jsonb",
                _ => "'x'",
            },
        }));

        await using var insert = connection.CreateCommand();
        insert.CommandText = $"INSERT INTO public.\"AspNetUsers\" ({names}) VALUES ({values})";
        AddParameter(insert, "id", id);
        AddParameter(insert, "email", email);
        await insert.ExecuteNonQueryAsync();

        // Email and NormalizedEmail are NULLABLE columns (a phone-keyed account has neither), so the
        // required-columns insert above did not set them — and they are exactly what the migration matches on.
        await using var identify = connection.CreateCommand();
        identify.CommandText =
            "UPDATE public.\"AspNetUsers\" SET \"Email\" = @email, \"NormalizedEmail\" = upper(@email), "
            + "\"UserName\" = @email, \"NormalizedUserName\" = upper(@email) WHERE \"Id\" = @id";
        AddParameter(identify, "id", id);
        AddParameter(identify, "email", email);
        await identify.ExecuteNonQueryAsync();
    }

    private sealed record Entry(
        Guid ActorId, string? LegacyActor, string Action, string? SubjectKind, Guid? SubjectId, Guid? SubjectStudioId, string? Reason);

    private static async Task<Dictionary<Guid, Entry>> ReadEntriesAsync(DbConnection connection)
    {
        var rows = new Dictionary<Guid, Entry>();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, actor_id, legacy_actor, action, subject_kind, subject_id, subject_studio_id, reason "
            + "FROM platform.operator_audit_entries";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows[reader.GetGuid(0)] = new Entry(
                reader.GetGuid(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetGuid(5),
                reader.IsDBNull(6) ? null : reader.GetGuid(6),
                reader.IsDBNull(7) ? null : reader.GetString(7));
        }

        return rows;
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
