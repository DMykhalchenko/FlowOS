// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

// Ticks the projection's two out-of-band passes. Deliberately thin, like OutboxDrainWorker beside it:
// everything worth asserting lives in PersonalDataActorResolver and PersonalDataEraser, each of which
// a test can run once and inspect.
//
// Erasure runs FIRST, and the order is not arbitrary: both passes are bounded per tick, and if the
// resolver were to exhaust the tick, an outstanding erasure would wait another interval. Removing
// somebody's data is the obligation with a legal clock on it; attaching records to an account is not.
//
// A pass that dies is quiet in exactly the way that matters. Records keep arriving and landing in
// nobody's file, so an export stays technically correct and progressively less complete; erasures keep
// being recorded and not carried out, so data somebody asked to be rid of simply stays. Neither
// announces itself. The heartbeat (worker:personal-data-projection on /health/deep) is what turns that
// silence into a signal.
public sealed class PersonalDataProjectionWorker : PeriodicWorker
{
    public static readonly TimeSpan ResolutionInterval = TimeSpan.FromSeconds(30);

    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopes;

    public PersonalDataProjectionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopes,
        ILogger<PersonalDataProjectionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopes = scopes;
    }

    // Unlike the drain, this is not racing a user-visible effect: a record that waits half a minute for
    // its account costs nothing, and an export is requested in days, not seconds.
    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();

        var eraser = scope.ServiceProvider.GetRequiredService<PersonalDataEraser>();
        await eraser.EraseAsync(BatchSize, cancellationToken).ConfigureAwait(false);

        var resolver = scope.ServiceProvider.GetRequiredService<PersonalDataActorResolver>();
        await resolver.ResolveAsync(BatchSize, cancellationToken).ConfigureAwait(false);
    }
}
