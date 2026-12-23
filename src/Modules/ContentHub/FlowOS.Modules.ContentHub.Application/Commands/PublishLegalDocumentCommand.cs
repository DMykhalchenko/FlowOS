// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

/// <param name="Reason">DEC-306 (#7560): why the operator publishes — required, and asked for before anything changes.</param>
/// <param name="EffectiveFrom">
/// When the version takes legal effect. Null means now. A future date announces the version instead (DEC-304 item 3): the aggregate
/// decides whether it may — the rule has one owner (<c>legal.effective_date_in_future</c>, <c>legal.effective_date_too_soon</c>) — and the
/// version in force stays in force until that date. A backdated one is legitimate: a document may have taken effect before anyone got round to entering it.
/// </param>
public sealed record PublishLegalDocumentCommand(
    LegalDocumentId Id, OperatorContext Operator, string Reason, DateTimeOffset? EffectiveFrom = null);

public sealed class PublishLegalDocumentHandler
{
    private readonly ILegalDocumentRepository _repository;

    private readonly TimeProvider _clock;

    public PublishLegalDocumentHandler(ILegalDocumentRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    /// <summary>
    /// Supersedes the current version and publishes the new one — ordered, and in one transaction.
    /// </summary>
    /// <remarks>
    /// <para>At most one Published row per kind is enforced by a PARTIAL UNIQUE INDEX in the database
    /// (<c>uq_legal_documents_kind_published</c>), not by the aggregate — no aggregate can see a sibling
    /// row. Get the order wrong and it surfaces as a raw 23505 reaching the caller as a
    /// <c>DbUpdateException</c> carrying a Postgres constraint name; drop the transaction and a failure
    /// after the supersede leaves the platform with NO published policy at all, which is worse than the
    /// error — <c>/privacy</c> degrades to "not available yet" and nothing reports that consent is now
    /// being collected against nothing.</para>
    ///
    /// <para><b>One <c>SaveChangesAsync</c> is NOT enough, which is the non-obvious part.</b> Postgres
    /// checks a unique index immediately, per statement, not at commit — and EF chooses the order of the
    /// UPDATEs inside a single save. The first version of this handler did exactly that and passed, then
    /// failed on the very next run of the same test with 23505: EF had emitted the publish before the
    /// supersede. So the ordering comes from two saves inside
    /// <see cref="ILegalDocumentRepository.ExecuteInTransactionAsync"/>, and the atomicity from that
    /// transaction. Found only against a real database (<c>LegalDocumentPublishTransactionTests</c>) —
    /// no in-memory fake models an index.</para>
    /// </remarks>
    public async Task<LegalDocumentVersionDto> HandleAsync(PublishLegalDocumentCommand command, CancellationToken ct)
    {
        var reason = command.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new InvalidOperationException("legal.reason_required");

        var document = await _repository.FindByIdAsync(command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("legal.not_found");

        var now = _clock.GetUtcNow();
        var effectiveFrom = command.EffectiveFrom ?? now;
        var announcing = effectiveFrom > now;
        var current = await _repository.FindPublishedAsync(document.Kind, ct).ConfigureAwait(false);

        // While a version waits for its date, no other version of the kind is published — neither another announcement nor an immediate one: at the date the sweep
        // would put the older text back in force over the newer. Checked before the aggregate speaks, so it is refused for what it is, not for its date.
        if (await _repository.FindAnnouncedAsync(document.Kind, ct).ConfigureAwait(false) is { } waiting && waiting.Id != document.Id)
            throw new InvalidOperationException("legal.announcement_pending");

        // Republishing the version that is already current is refused by the aggregate as an invalid
        // transition. The identity check is what stops it superseding ITSELF on the way there. An announced version supersedes nothing yet:
        // the one in force stays until the date, and the activation sweep does the replacing.
        var superseding = !announcing && current is not null && current.Id != document.Id ? current : null;

        // D32-K-L2: a version that follows another must say what changed. «Another» is any version of this kind that was ever in force, not only the current one.
        var previousVersionExists = (await _repository.ListAsync(document.Kind, ct).ConfigureAwait(false))
            .Any(d => d.Id != document.Id && d.Status is LegalDocumentStatus.Published or LegalDocumentStatus.Superseded);

        await _repository.ExecuteInTransactionAsync(async inner =>
        {
            if (superseding is not null)
            {
                superseding.Supersede(now);
                await _repository.SaveChangesAsync(inner).ConfigureAwait(false);
            }

            document.Publish(effectiveFrom, now, command.Operator.Actor, reason.Length > 500 ? reason[..500] : reason, previousVersionExists);
            await _repository.SaveChangesAsync(inner).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);

        return LegalDocumentVersionDto.From(document);
    }
}
