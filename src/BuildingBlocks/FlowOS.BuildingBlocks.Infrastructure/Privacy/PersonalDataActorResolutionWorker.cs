// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

// Ticks the account-resolution pass. Deliberately thin, like OutboxDrainWorker beside it: everything
// worth asserting lives in PersonalDataActorResolver, which a test can run once and inspect.
//
// A pass that dies is quiet in the way that matters here — records keep arriving and keep landing in
// nobody's file, so an export stays technically correct and progressively less complete. The heartbeat
// (worker:personal-data-actor-resolution on /health/deep) is what turns that into a signal.
public sealed class PersonalDataActorResolutionWorker : PeriodicWorker
{
    public static readonly TimeSpan ResolutionInterval = TimeSpan.FromSeconds(30);

    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopes;

    public PersonalDataActorResolutionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopes,
        ILogger<PersonalDataActorResolutionWorker> logger)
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
        var resolver = scope.ServiceProvider.GetRequiredService<PersonalDataActorResolver>();
        await resolver.ResolveAsync(BatchSize, cancellationToken).ConfigureAwait(false);
    }
}
