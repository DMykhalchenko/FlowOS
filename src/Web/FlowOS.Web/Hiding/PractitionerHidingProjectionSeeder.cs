// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Hiding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Hiding;

/// <summary>
/// #9975, DEC-139 item 7 — seeds the Practitioner module's hiding projection by replaying every <c>SubjectHidingChanged</c> in the outbox log in <c>Sequence</c> order, then marks it ready.
/// Until that mark is set the projection is «not ready» and every public list hides everyone (item 8) — so a hide recorded before this consumer existed takes effect on the first start after the deploy.
/// </summary>
/// <remarks>
/// Safe beside the live drain: the apply is idempotent and version-ordered, so an event the drain delivers while the replay runs is simply a repeat. A replay that fails part-way does NOT mark the
/// projection ready, and the next start tries again; the failure shows as an unhealthy «hiding-projections» check, and the public lists stay empty rather than showing someone who was hidden.
/// The outbox rows stay in the log after delivery (OutboxDrainer stamps them handled), so there is always something to replay.
/// </remarks>
public sealed class PractitionerHidingProjectionSeeder
{
    private const int BatchSize = 500;

    private readonly OutboxDbContext _outbox;
    private readonly SubjectHidingChangedPractitionerHandler _handler;
    private readonly IHiddenActorProjection _projection;
    private readonly ILogger<PractitionerHidingProjectionSeeder> _logger;

    public PractitionerHidingProjectionSeeder(
        OutboxDbContext outbox, SubjectHidingChangedPractitionerHandler handler, IHiddenActorProjection projection, ILogger<PractitionerHidingProjectionSeeder> logger)
    {
        _outbox = outbox;
        _handler = handler;
        _projection = projection;
        _logger = logger;
    }

    /// <summary>Returns the number of events replayed; 0 and no mark when the projection was already seeded.</summary>
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        if (await _projection.IsSeededAsync(cancellationToken).ConfigureAwait(false))
            return 0;

        var replayed = 0;
        var cursor = 0L;
        while (true)
        {
            var batch = await _outbox.Messages
                .AsNoTracking()
                .Where(m => m.Sequence > cursor && m.EventType == _handler.EventType)
                .OrderBy(m => m.Sequence)
                .Take(BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                break;

            foreach (var message in batch)
            {
                try
                {
                    await _handler.HandleAsync(message, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Hiding projection (Practitioner) replay stopped at outbox message {Sequence}: the payload cannot be applied, so the projection stays not ready", message.Sequence);
                    throw;
                }

                replayed++;
                cursor = message.Sequence;
            }
        }

        await _projection.MarkSeededAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Hiding projection (Practitioner) seeded: {Replayed} SubjectHidingChanged event(s) replayed", replayed);
        return replayed;
    }
}
