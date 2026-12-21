// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Web;

// Workaround: #1101 moved CRM/Attendance/Notifications migration history from the shared
// public.__EFMigrationsHistory into per-schema tables (crm/attendance/notifications).
// Pre-#1101 databases still have history rows only in public; the per-schema tables are
// empty, so EF re-runs InitialSchema and collides with existing tables (42P07 on startup).
// This backfill copies each module's rows from public into its per-schema table before
// MigrateAsync runs. It is idempotent (ON CONFLICT DO NOTHING) and guarded against the
// #1052 half-migrated case (skips backfill for any module whose key table is absent,
// letting EF run the migration fresh and create missing tables).
// Remove when all pre-#1101 volumes have been retired — tracked in #1104.
internal static class MigrationHistoryBackfill
{
    internal static async Task RunAsync(
        CrmDbContext crm,
        AttendanceDbContext attendance,
        NotificationsDbContext notifications)
    {
        // The context's own connection, not a new one from its connection string: with a named data source the string carries no password.
        await crm.Database.OpenConnectionAsync();
        try
        {
            var conn = (NpgsqlConnection)crm.Database.GetDbConnection();

            // Schema names are compile-time constants, not user input — no injection risk.
            await BackfillAsync(conn, "crm", crm.Database.GetMigrations().ToList(), "clients");
            await BackfillAsync(conn, "attendance", attendance.Database.GetMigrations().ToList(), "attendance_records");
            await BackfillAsync(conn, "notifications", notifications.Database.GetMigrations().ToList(), "notification_requests");
        }
        finally
        {
            await crm.Database.CloseConnectionAsync();
        }
    }

    private static async Task BackfillAsync(
        NpgsqlConnection conn,
        string schema,
        List<string> migrationIds,
        string guardTable)
    {
        if (await HasHistoryRowsAsync(conn, schema))
            return; // Already on #1101+ schema or fresh DB — nothing to do.

        var rows = await GetPublicRowsAsync(conn, migrationIds);
        if (rows.Count == 0)
            return; // Fresh database; EF will build history from scratch.

        // Guard: if the module's key table is missing the DB is in the #1052 half-migrated
        // state. Skip backfill and let EF re-run the migration to create the missing tables.
        if (!await TableExistsAsync(conn, schema, guardTable))
            return;

        await EnsureHistoryTableAsync(conn, schema);

        foreach (var (id, version) in rows)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                INSERT INTO {schema}."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES ($1, $2)
                ON CONFLICT DO NOTHING
                """;
            cmd.Parameters.AddWithValue(id);
            cmd.Parameters.AddWithValue(version);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static async Task<bool> HasHistoryRowsAsync(NpgsqlConnection conn, string schema)
    {
        await using var checkExists = conn.CreateCommand();
        checkExists.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = $1 AND table_name = '__EFMigrationsHistory'
            )
            """;
        checkExists.Parameters.AddWithValue(schema);
        if (!(bool)(await checkExists.ExecuteScalarAsync())!)
            return false;

        await using var checkRows = conn.CreateCommand();
        checkRows.CommandText = $"SELECT EXISTS (SELECT 1 FROM {schema}.\"__EFMigrationsHistory\" LIMIT 1)";
        return (bool)(await checkRows.ExecuteScalarAsync())!;
    }

    private static async Task<List<(string Id, string Version)>> GetPublicRowsAsync(
        NpgsqlConnection conn, List<string> migrationIds)
    {
        await using var checkExists = conn.CreateCommand();
        checkExists.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = 'public' AND table_name = '__EFMigrationsHistory'
            )
            """;
        if (!(bool)(await checkExists.ExecuteScalarAsync())!)
            return [];

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT "MigrationId", "ProductVersion"
            FROM public."__EFMigrationsHistory"
            WHERE "MigrationId" = ANY($1)
            """;
        cmd.Parameters.AddWithValue(migrationIds.ToArray());

        var result = new List<(string, string)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add((reader.GetString(0), reader.GetString(1)));
        return result;
    }

    private static async Task<bool> TableExistsAsync(NpgsqlConnection conn, string schema, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = $1 AND table_name = $2
            )
            """;
        cmd.Parameters.AddWithValue(schema);
        cmd.Parameters.AddWithValue(table);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task EnsureHistoryTableAsync(NpgsqlConnection conn, string schema)
    {
        await using var schemaCmd = conn.CreateCommand();
        schemaCmd.CommandText = $"CREATE SCHEMA IF NOT EXISTS {schema}";
        await schemaCmd.ExecuteNonQueryAsync();

        await using var tableCmd = conn.CreateCommand();
        tableCmd.CommandText = $"""
            CREATE TABLE IF NOT EXISTS {schema}."__EFMigrationsHistory" (
                "MigrationId" character varying(150) NOT NULL,
                "ProductVersion" character varying(32) NOT NULL,
                PRIMARY KEY ("MigrationId")
            )
            """;
        await tableCmd.ExecuteNonQueryAsync();
    }
}
