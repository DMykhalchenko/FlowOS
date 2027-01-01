// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #3088 — the participant's own word, and the host's arbitration over it.
//
// AUTHORIZATION IS PRESENCE, NOT TENANCY (#2595). `Self` is the CALLER's own subject and the aggregate
// resolves only that subject's part, refusing anyone with no expected part
// (`act.no_expected_part_for_subject`). TenantId here scopes the LOOKUP — which occurrence — and must
// never be turned into a claim requirement on the caller: a student is a platform user with no TenantId
// at all, so demanding one makes the closing form unreachable for every person it is written for. That
// already happened once, to the reflection surface, which "had never been opened".

public sealed record ConfirmOwnPresenceCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Self);

public sealed class ConfirmOwnPresenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly TimeProvider _clock;

    public ConfirmOwnPresenceHandler(IActOccurrenceRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(ConfirmOwnPresenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.ConfirmOwnPresence(command.Self, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record DeclineOwnPresenceCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Self);

public sealed class DeclineOwnPresenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly TimeProvider _clock;

    public DeclineOwnPresenceHandler(IActOccurrenceRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DeclineOwnPresenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.DeclineOwnPresence(command.Self, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// The host settles a disagreement. `Resolution` is REQUIRED and positional — there is no sensible default
// for "what did the host decide", and a default would let a caller resolve a dispute by omission.
public sealed record HostResolvePresenceCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Subject,
    PartFulfilment Resolution,
    TrustSubjectRef Host,
    bool ActingAsHost = false);

public sealed class HostResolvePresenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly TimeProvider _clock;

    public HostResolvePresenceHandler(IActOccurrenceRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(HostResolvePresenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.HostResolvePresence(command.Subject, command.Resolution, command.Host, _clock.GetUtcNow(), command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
