using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Attendance.Infrastructure;

// DEC-059 — the background half of the Seal trigger: a host who never confirms shouldn't leave an
// occurrence open forever (that would block AttendanceMarked republish and the reflection inbox
// indefinitely). Sweeps for occurrences still Open OR Closing whose class ended more than the grace
// window ago and times each one out via TimeoutSealActOccurrenceCommand (resolves Pending parts to
// NotFulfilled — a recorded fact, never a trust evaluation — then seals; invariant 3).
//
// #3143 — the grace is measured from the class's ExpectedEndAt (#3087), not OpenedAt. Under clock-driven
// opening (#3142) OpenedAt is when the sweep opened the class, not when it ran, so the 24h here is "24h
// after the class was meant to END" — DEC-059's rule stated literally at last.
internal sealed class OccurrenceTimeoutService : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan GraceWindow = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OccurrenceTimeoutService> _logger;

    public OccurrenceTimeoutService(IServiceScopeFactory scopeFactory, ILogger<OccurrenceTimeoutService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(SweepInterval, stoppingToken);

            try
            {
                await RunSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during ActOccurrence timeout sweep");
            }
        }
    }

    private async Task RunSweepAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - GraceWindow;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        var handler = scope.ServiceProvider.GetRequiredService<TimeoutSealActOccurrenceHandler>();

        var overdue = await repository.FindOpenPastGraceAsync(cutoff, cancellationToken).ConfigureAwait(false);
        var timedOut = 0;

        foreach (var occurrence in overdue)
        {
            try
            {
                await handler.HandleAsync(
                    new TimeoutSealActOccurrenceCommand(new TenantId(occurrence.TenantId), new ActOccurrenceId(occurrence.OccurrenceId)),
                    cancellationToken).ConfigureAwait(false);
                timedOut++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One occurrence's failure must not abort the sweep for the rest.
                //
                // #3125 review — this caught only InvalidOperationException, which was right while the
                // handler touched nothing but the repository and the aggregate. It now also drives
                // consumption (#3120), which reaches CRM, Booking and a write in Memberships: a
                // DbUpdateException or NpgsqlException is not an InvalidOperationException, so any of
                // them would have escaped and killed the WHOLE sweep — leaving every later occurrence
                // unsealed. The irony worth keeping: the unique-index refusal that #3099 built arrives
                // precisely as a DbUpdateException.
                //
                // Cancellation still propagates: a stopping host is not a failed occurrence.
                _logger.LogWarning(ex, "Failed to timeout-seal ActOccurrence {OccurrenceId}", occurrence.OccurrenceId);
            }
        }

        if (timedOut > 0)
            _logger.LogInformation("Timeout-sealed {Count} ActOccurrence(s) past the 24h grace window", timedOut);
    }
}
