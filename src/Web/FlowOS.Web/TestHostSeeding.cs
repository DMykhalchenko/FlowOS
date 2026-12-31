// SPDX-License-Identifier: Apache-2.0
using System.Data;
using System.Data.Common;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Web;

internal static class TestHostSeeding
{
    // For a test host that runs as Production or Staging: its factory sets it, the application never does.
    public const string Setting = "Testing:SeedOnlyExistingTables";

    // #13911: most test hosts point at no database, or at one without the seeded tables, and every start-up seeding attempt
    // there wrote error entries into the ci log. Asked over the plain ADO connection, which logs nothing; EF's own open and
    // commands would log the very errors this is here to avoid. Only a test host is ever asked: elsewhere the seeding is
    // tried and a failure is an error.
    public static async Task<bool> LacksTableAsync(
        this IHostEnvironment environment, IConfiguration configuration, DbContext database, string table)
    {
        var testHost = environment.IsEnvironment("Test") || configuration.GetValue<bool>(Setting);
        if (!testHost || !database.Database.IsNpgsql())
            return false;

        DbConnection? connection = null;
        var wasClosed = false;
        try
        {
            // A connection string with no Host refuses already here.
            connection = database.Database.GetDbConnection();
            wasClosed = connection.State == ConnectionState.Closed;
            if (wasClosed)
                await connection.OpenAsync().ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT to_regclass(@table) IS NULL";
            command.Parameters.Add(new NpgsqlParameter("table", table));
            return await command.ExecuteScalarAsync().ConfigureAwait(false) is true;
        }
        catch (Exception ex) when (ex is NpgsqlException or SocketException or ArgumentException or InvalidOperationException)
        {
            return true;
        }
        finally
        {
            if (wasClosed)
                await connection!.CloseAsync().ConfigureAwait(false);
        }
    }
}
