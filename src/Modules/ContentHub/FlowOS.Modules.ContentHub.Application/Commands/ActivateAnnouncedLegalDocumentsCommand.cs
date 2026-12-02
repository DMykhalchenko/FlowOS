// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.ContentHub.Application.Commands;

// Internal sweep — no public command, so it carries no actor (the operator's decision is the publish that announced the version).
public sealed record ActivateAnnouncedLegalDocumentsCommand(
    DateTimeOffset Now, int BatchSize = ActivateAnnouncedLegalDocumentsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 20;
}

// DEC-304 item 3 (D34-K-L2a): an announced version becomes the instrument in force at its date, and not before.
public sealed class ActivateAnnouncedLegalDocumentsHandler
{
    private readonly ILegalDocumentRepository _repository;
    private readonly ILogger<ActivateAnnouncedLegalDocumentsHandler> _logger;

    public ActivateAnnouncedLegalDocumentsHandler(ILegalDocumentRepository repository, ILogger<ActivateAnnouncedLegalDocumentsHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    // One version per transaction. At most one Published row per kind is a partial unique index checked per statement, so the version
    // in force is superseded and saved first, the announced one activated and saved second — the same two ordered saves as the publish
    // (PublishLegalDocumentHandler). A failure leaves the old version in force: the sweep finds the row again on its next tick.
    public async Task<int> HandleAsync(ActivateAnnouncedLegalDocumentsCommand command, CancellationToken ct)
    {
        var due = await _repository.GetAnnouncedDueAsync(command.Now, command.BatchSize, ct).ConfigureAwait(false);

        var activated = 0;
        foreach (var document in due)
        {
            try
            {
                var inForce = await _repository.FindPublishedAsync(document.Kind, ct).ConfigureAwait(false);
                await _repository.ExecuteInTransactionAsync(async inner =>
                {
                    if (inForce is not null && inForce.Id != document.Id)
                    {
                        inForce.Supersede(command.Now);
                        await _repository.SaveChangesAsync(inner).ConfigureAwait(false);
                    }

                    document.Activate(command.Now);
                    await _repository.SaveChangesAsync(inner).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
                activated++;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "Legal document {Kind} v{Version} could not be activated; the version in force stays and the next sweep tries again.", document.Kind, document.Version.Value);
            }
        }

        return activated;
    }
}
