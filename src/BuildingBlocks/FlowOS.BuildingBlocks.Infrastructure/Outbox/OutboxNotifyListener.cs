// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Holds one LISTEN connection to the outbox channel and turns each NOTIFY into OutboxWake.Notify() (#7839, D24-A0-9).
//
// The connection is OUTSIDE the pool and long-lived: a pooled connection is returned and reused, and a LISTEN dies with
// the session. It is the same need as the signal backplane (#7453), which is why the connection handling is kept this
// small and does one thing.
//
// A dead listener costs latency, never delivery — the drain keeps its interval — so everything here is best-effort and
// nothing escapes ExecuteAsync: a BackgroundService that throws takes the host down, and a notification channel is not
// worth that. Every drop is logged, and every successful (re)connect wakes the drain once, because anything committed while
// nobody was listening is otherwise waiting for the next interval.
public sealed class OutboxNotifyListener : BackgroundService
{
    // Written by the trigger in migration AddOutboxNotifyTrigger.
    public const string Channel = "flowos_outbox";

    public const string ApplicationName = "flowos-outbox-listener";

    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly string _connectionString;
    private readonly OutboxWake _wake;
    private readonly ILogger<OutboxNotifyListener> _logger;

    public OutboxNotifyListener(string connectionString, OutboxWake wake, ILogger<OutboxNotifyListener> logger)
    {
        _connectionString = connectionString;
        _wake = wake;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "The outbox LISTEN connection is down; the drain keeps its {Interval} interval until it is back (retry in {Retry})",
                    OutboxDrainWorker.DrainInterval,
                    RetryDelay);
            }

            try
            {
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // Returns only by throwing: a connection that is up never completes WaitAsync.
    private async Task ListenAsync(CancellationToken stoppingToken)
    {
        // Pooling off: this connection is the session LISTEN lives in. Keep-alives, so a half-dead TCP connection is
        // noticed instead of waited on for ever.
        var builder = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            ApplicationName = ApplicationName,
            Pooling = false,
            Multiplexing = false,
            KeepAlive = 30,
            TcpKeepAlive = true,
            TcpKeepAliveTime = 30,
            TcpKeepAliveInterval = 10,
        };

        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(stoppingToken).ConfigureAwait(false);

        connection.Notification += (_, _) => _wake.Notify();

        await using (var listen = new NpgsqlCommand($"LISTEN {Channel}", connection))
            await listen.ExecuteNonQueryAsync(stoppingToken).ConfigureAwait(false);

        _logger.LogInformation("Listening on {Channel}; the outbox drain wakes on insert", Channel);

        // Rows committed while nobody listened are waiting: drain once now rather than at the next interval.
        _wake.Notify();

        while (true)
            await connection.WaitAsync(stoppingToken).ConfigureAwait(false);
    }
}
