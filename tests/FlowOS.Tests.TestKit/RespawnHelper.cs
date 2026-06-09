using Npgsql;
using Respawn;

namespace FlowOS.Tests.TestKit;

/// <summary>
/// Fast PostgreSQL reset between integration test classes (Respawn). Resets the FlowOS module
/// schemas, leaving the EF migrations-history intact so the schema does not need re-creating.
/// </summary>
public static class RespawnHelper
{
    /// <summary>The per-module schemas FlowOS owns. Tables in these are truncated on reset.</summary>
    public static readonly string[] FlowOsSchemas =
    [
        "platform", "integrations", "scheduling", "booking", "crm", "attendance",
        "notifications", "memberships", "payments", "gamification", "shop",
        "practitioner", "content_hub", "telegram",
    ];

    /// <summary>Creates a reusable respawner for the connection. Pass schemas to override the default set.</summary>
    public static async Task<Respawner> CreateAsync(string connectionString, params string[] schemas)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);

        return await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = schemas.Length > 0 ? schemas : FlowOsSchemas,
            TablesToIgnore = [new Respawn.Graph.Table("__EFMigrationsHistory")],
        }).ConfigureAwait(false);
    }

    /// <summary>Truncates the data in the respawner's scope. Run between integration test classes.</summary>
    public static async Task ResetAsync(string connectionString, Respawner respawner)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await respawner.ResetAsync(connection).ConfigureAwait(false);
    }
}
