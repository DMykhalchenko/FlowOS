// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layer 8) — the stamp «confidential by default» is written when a class is created, opened or edited, and this sweep makes it a property of the state rather than of those events: every class of a confidential
// discipline that already exists when the rule goes on, and any a path that does not pass the handlers (an import, a hosting request) leaves behind, is stamped within the hour. Stamping an already stamped class changes nothing,
// so the sweep is safe to repeat; it only turns the default on, never off. Dark with the release flag, like the rule.
internal sealed class ConfidentialDefaultBackfillWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private const int PageSize = 200;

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
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var defaults = scope.ServiceProvider.GetRequiredService<IConfidentialClassDefaults>();
        var names = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()
            .Where(e => e.Confidential).Select(e => e.Name.ToLowerInvariant()).ToList();
        if (names.Count == 0)
            return;

        var stamped = 0;
        var skipped = 0;
        while (true)
        {
            // A stamped class leaves this filter; one the rule does not reach (a space's own class) stays in it, so the page skips past those instead of reading them again.
            var page = await db.ScheduleSlots
                .Where(s => !s.ConfidentialByDefault && s.Discipline != null && names.Contains(s.Discipline.ToLower()))
                .OrderBy(s => s.Id)
                .Skip(skipped)
                .Take(PageSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (page.Count == 0)
                break;

            foreach (var slot in page)
            {
                ConfidentialDefaultStamp.Apply(slot, defaults);
                if (slot.ConfidentialByDefault)
                    stamped++;
                else
                    skipped++;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (stamped > 0)
            _logger.LogInformation("Stamped {Stamped} class(es) confidential by default.", stamped);
    }
}
