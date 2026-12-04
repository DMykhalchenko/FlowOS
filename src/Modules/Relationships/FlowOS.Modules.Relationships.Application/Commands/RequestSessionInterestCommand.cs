// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record RequestSessionInterestCommand(
    PlatformActorId StudentId,
    PlatformActorId PractitionerId,
    DateTimeOffset WindowStartsAt,
    SeekWhen When,
    SessionFormat Format,
    string? Note,
    TenantId? StudioHint,
    string? Discipline = null);

// TRC-INTEREST-001 (#6232). The checks that span more than one request, or more than one aggregate, live here
// because no single SessionInterestRequest can see them.
public sealed class RequestSessionInterestHandler
{
    // INV-REL-010. Small on purpose: an open request is a thing the practitioner is asked to answer, and three
    // unanswered ones to the same person is already a lot to ask.
    public const int MaxOpenRequestsPerPractitioner = 3;

    private readonly ISessionInterestRequestRepository _requests;
    private readonly IEdgeRepository _edges;
    private readonly IPractitionerExistenceProbe _practitioners;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly TimeProvider _clock;

    public RequestSessionInterestHandler(
        ISessionInterestRequestRepository requests,
        IEdgeRepository edges,
        IPractitionerExistenceProbe practitioners,
        IDisciplineTaxonomyReader taxonomy,
        TimeProvider? clock = null)
    {
        _requests = requests;
        _edges = edges;
        _practitioners = practitioners;
        _taxonomy = taxonomy;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<SessionInterestRequestId> HandleAsync(RequestSessionInterestCommand command, CancellationToken cancellationToken)
    {
        // Both refusals raise the SAME code (owner decision, #6232): a blocked student must not be able to tell
        // a block from "not a practitioner". The block runs in the practitioner → student direction, as
        // FollowBlock.Open records it.
        var isPractitioner = await _practitioners.IsPractitionerAsync(command.PractitionerId, cancellationToken).ConfigureAwait(false);
        var block = isPractitioner
            ? await _edges.FindFollowBlockAsync(command.PractitionerId, command.StudentId, cancellationToken).ConfigureAwait(false)
            : null;
        if (!isPractitioner || block is not null)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestUnavailable);

        var discipline = CanonicalDiscipline(command.Discipline);
        var window = new RequestedWindow(ToStoredPrecision(command.WindowStartsAt));

        if (await _requests.HasOpenForWindowAsync(command.StudentId, command.PractitionerId, window, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.DuplicateInterestRequest);

        var open = await _requests.CountOpenAsync(command.StudentId, command.PractitionerId, cancellationToken).ConfigureAwait(false);
        if (open >= MaxOpenRequestsPerPractitioner)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TooManyOpenRequests);

        var request = SessionInterestRequest.Request(
            command.StudentId, command.PractitionerId, window, command.When, command.Format, command.Note, command.StudioHint, _clock.GetUtcNow(), discipline);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }

    // D52-X29 (#11658): the discipline is optional, and when given it is a catalogue entry, stored under the catalogue's own
    // spelling of its key — «Що» groups requests by it later (#7464), so «vinyasa» and «Vinyasa» must not become two.
    private string? CanonicalDiscipline(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return null;

        var key = requested.Trim();
        var entry = _taxonomy.GetAll().FirstOrDefault(e => string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase));
        return entry?.Name ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestDisciplineUnknown);
    }

    // The dedup check and the unique index must compare the SAME value. timestamptz accepts only UTC and keeps
    // microseconds, while a .NET tick is 100ns — an un-truncated window would never equal its stored copy, so
    // the check would miss every duplicate and leave the index to catch them all.
    private static DateTimeOffset ToStoredPrecision(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % 10));
    }
}
