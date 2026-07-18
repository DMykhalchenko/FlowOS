using FlowOS.Tests.TestKit;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.TestKit;

// #2995. The rule for OutboxSchema.EnsureCreated used to depend on which modules a world contained —
// before migrations for a world without Platform, and not at all for a world with it. Two opposite
// rules for one line is a trap that stays invisible until the two worlds meet, which is exactly how it
// was found (#2987's kit hit 42P07 where the payments-only fixture had always been fine).
//
// This pins the property that replaced them: the call is safe AFTER migrations, whatever the world
// contains. The wide world is covered here; the narrow one by PaymentWebhookEndpointTests, which now
// calls it in the same position.
public sealed class OutboxOrderIndependenceTests
{
    [Fact]
    [Trait("Category", "RequiresContainer")]
    public async Task EnsureCreated_AfterMigrations_IsSafeInAWorldWhosePlatformMigrationOwnsTheTable()
    {
        await using var world = await ScenarioWorld.StartAsync();

        // Platform's migration has already created flowos.outbox_messages. Before #2995 this call would
        // have been made only in worlds without Platform — here it must simply find the table and stop.
        await OutboxSchema.EnsureCreatedAsync(world.ConnectionString);
        await OutboxSchema.EnsureCreatedAsync(world.ConnectionString);   // and stay safe when repeated

        Assert.True(await OutboxTableExistsAsync(world.ConnectionString));
    }

    private static async Task<bool> OutboxTableExistsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT to_regclass('flowos.outbox_messages') IS NOT NULL", connection);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
