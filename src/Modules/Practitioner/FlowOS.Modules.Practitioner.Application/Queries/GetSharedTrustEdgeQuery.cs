// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #4383 — owner ruling (2026-08-24): a participant may see the trust edge between themselves and
// another actor they share an event/relationship with. This is NOT the anonymous/public discovery
// signal DEC-035/036/037 forbid — Viewer is always the caller's own actor (enforced by the Web
// endpoint, which reads it from claims rather than accepting it as a parameter), and Counterpart's
// balance/other entries stay invisible; only entries BOTH appear on together are returned.
//
// TrustLedgerEntry.Subjects already carries this — the gap was that no query read it from this
// direction (GetTrustLedgerQuery/GetTrustLedgerEntriesQuery only ever return one actor's whole ledger).
public sealed record GetSharedTrustEdgeQuery(PlatformActorId Viewer, PlatformActorId Counterpart);

public sealed class GetSharedTrustEdgeHandler
{
    private readonly ITrustLedgerRepository _repository;

    public GetSharedTrustEdgeHandler(ITrustLedgerRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TrustLedgerEntryDto>> HandleAsync(
        GetSharedTrustEdgeQuery query, CancellationToken cancellationToken)
    {
        if (query.Viewer == query.Counterpart)
            throw new InvalidOperationException("trust.counterpart_must_differ_from_viewer");

        var viewerSubject = TrustSubjectRef.From(query.Viewer);
        var counterpartSubject = TrustSubjectRef.From(query.Counterpart);

        // A shared act's entry is appended to whichever actor is its RECIPIENT (AppendActEntryHandler
        // takes one Actor), not mirrored onto every subject's ledger — so the edge can only be
        // reconstructed by reading BOTH ledgers and keeping whichever entries name the other party.
        var viewerLedger = await _repository.FindByActorAsync(query.Viewer, cancellationToken).ConfigureAwait(false);
        var counterpartLedger = await _repository.FindByActorAsync(query.Counterpart, cancellationToken).ConfigureAwait(false);

        var shared = new List<TrustLedgerEntry>();
        if (viewerLedger is not null)
            shared.AddRange(viewerLedger.Entries.Where(e => e.Subjects.Contains(counterpartSubject)));
        if (counterpartLedger is not null)
            shared.AddRange(counterpartLedger.Entries.Where(e => e.Subjects.Contains(viewerSubject)));

        return shared
            .DistinctBy(e => e.Id)
            .OrderByDescending(e => e.OccurredAt)
            .Select(TrustLedgerEntryDto.From)
            .ToList();
    }
}
