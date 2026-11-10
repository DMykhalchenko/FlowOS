// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Hiding;

/// <summary>
/// #9975, DEC-139 item 7 — seeds every module's hiding projection that is not seeded yet by replaying the <c>SubjectHidingChanged</c> events of the outbox log in <c>Sequence</c> order, then marks that projection ready.
/// Until the mark is set a projection is «not ready» and every public read that uses it hides everyone (item 8) — so a hide recorded before a consumer existed takes effect on the first start after it ships.
/// </summary>
/// <remarks>
/// Safe beside the live drain: an apply is idempotent and version-ordered, so an event the drain delivers while the replay runs is simply a repeat. A replay that fails does NOT mark that module ready: the next start tries
/// again, the failure names the outbox <c>Sequence</c> it stopped at, and the «hiding-projections» health check says which module is still closed. One module failing does not stop the others from being seeded.
/// The outbox rows stay in the log after delivery (OutboxDrainer stamps them handled), so there is always something to replay.
/// </remarks>
public sealed class HidingProjectionSeeder
{
    private const int BatchSize = 500;

    private readonly OutboxDbContext _outbox;
    private readonly IReadOnlyList<IHidingConsumer> _consumers;
    private readonly ILogger<HidingProjectionSeeder> _logger;

    public HidingProjectionSeeder(OutboxDbContext outbox, IEnumerable<IHidingConsumer> consumers, ILogger<HidingProjectionSeeder> logger)
    {
        _outbox = outbox;
        _consumers = [.. consumers];
        _logger = logger;
    }

    /// <summary>Seeds every consumer not yet seeded; returns the modules that stayed closed because their replay failed.</summary>
    public async Task<IReadOnlyList<string>> SeedAsync(CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        foreach (var consumer in _consumers)
        {
            if (await consumer.IsSeededAsync(cancellationToken).ConfigureAwait(false))
                continue;

            try
            {
                var replayed = await ReplayAsync(consumer, cancellationToken).ConfigureAwait(false);
                await consumer.MarkSeededAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("Hiding projection ({Module}) seeded: {Replayed} SubjectHidingChanged event(s) replayed", consumer.Module, replayed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed.Add(consumer.Module);
                _logger.LogError(ex, "Hiding projection ({Module}) could not be seeded; its public reads stay empty until it is (DEC-139 item 8)", consumer.Module);
            }
        }

        return failed;
    }

    private async Task<int> ReplayAsync(IHidingConsumer consumer, CancellationToken cancellationToken)
    {
        var replayed = 0;
        var cursor = 0L;
        while (true)
        {
            var batch = await _outbox.Messages
                .AsNoTracking()
                .Where(m => m.Sequence > cursor && m.EventType == consumer.EventType)
                .OrderBy(m => m.Sequence)
                .Take(BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                return replayed;

            foreach (var message in batch)
            {
                try
                {
                    await consumer.HandleAsync(message, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Hiding projection ({Module}) replay stopped at outbox message {Sequence}: the payload cannot be applied, so the projection stays not ready", consumer.Module, message.Sequence);
                    throw;
                }

                replayed++;
                cursor = message.Sequence;
            }
        }
    }
}
