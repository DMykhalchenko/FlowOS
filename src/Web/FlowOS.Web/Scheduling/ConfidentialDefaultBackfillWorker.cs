// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layers 8–9) — the stamp «confidential by default» is written when a class is created, opened or edited, and this sweep makes it a property of the state rather than of those events: every class of a confidential
// discipline, and every class of a leader who declared one of the audiences that are, that already exists when the rule goes on, and any a path that does not pass the handlers (an import, a hosting request) leaves behind, is stamped within the hour. Stamping an already stamped class changes nothing,
// so the sweep is safe to repeat; it only turns the default on, never off. Dark with the release flag, like the rule.
internal sealed class ConfidentialDefaultBackfillWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<ConfidentialDefaultBackfillWorker> _logger;

    public ConfidentialDefaultBackfillWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        IReleaseFlagGate flags,
        ILogger<ConfidentialDefaultBackfillWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.SchedulingConfidentialClass))
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var stamper = scope.ServiceProvider.GetRequiredService<ConfidentialClassStamper>();
        var names = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()
            .Where(e => e.Confidential).Select(e => e.Name.ToLowerInvariant()).ToList();

        var stamped = await stamper.StampDisciplinesAsync(names, cancellationToken).ConfigureAwait(false);
        stamped += await stamper.StampClassAudiencesAsync(cancellationToken).ConfigureAwait(false);

        // The leaders who declared one of the audiences that make a class confidential: a two-column read of the profiles, narrowed in memory (the audiences are one converted column).
        var practitioners = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var leaders = (await practitioners.PractitionerProfiles.AsNoTracking()
                .Select(p => new { p.ActorId, p.Audiences })
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(p => ConfidentialClassDefaults.HasConfidentialAudience(p.Audiences))
            .Select(p => p.ActorId.Value)
            .ToList();
        foreach (var leader in leaders)
            stamped += await stamper.StampLeaderAsync(leader, cancellationToken).ConfigureAwait(false);

        if (stamped > 0)
            _logger.LogInformation("Stamped {Stamped} class(es) confidential by default.", stamped);
    }
}
