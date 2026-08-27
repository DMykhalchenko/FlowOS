// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-097 — the sole entry point that appends a joint-act row. Called only from the Web composition
// root's outbox-composed handler on OccurrenceSealed (owner ruling Q3 — an outbox caller is sanctioned
// here, unlike TrustLedger.AppendActEntry: this store is relationship metadata, not an economically
// consequential trust score). Idempotent — a retry of the same (teacher, client, occurrence) is a no-op.
public sealed record AppendTeacherClientActCommand(
    PlatformActorId TeacherId,
    PlatformActorId ClientActorId,
    TeacherClientActRole EdgeKind,
    Guid OccurrenceRef,
    DateTimeOffset OccurredAtUtc,
    // First-name-only snapshot for the profile's FIRST contact only (DEC-097); ignored on every
    // subsequent act for the same pair, since DisplayLabel is captured once and never re-synced.
    string? ClientDisplayLabel);

public sealed class AppendTeacherClientActHandler
{
    private readonly ITeacherClientRepository _repository;

    public AppendTeacherClientActHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task HandleAsync(AppendTeacherClientActCommand command, CancellationToken cancellationToken)
    {
        if (await _repository
                .ActExistsAsync(command.TeacherId, command.ClientActorId, command.OccurrenceRef, cancellationToken)
                .ConfigureAwait(false))
        {
            return;
        }

        var profile = await _repository
            .FindProfileAsync(command.TeacherId, command.ClientActorId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            profile = TeacherClientProfile.ProvisionOnFirstContact(
                command.TeacherId, command.ClientActorId, command.ClientDisplayLabel, command.OccurredAtUtc);
            await _repository.AddProfileAsync(profile, cancellationToken).ConfigureAwait(false);
        }

        var act = TeacherClientAct.Record(
            command.TeacherId, command.ClientActorId, command.EdgeKind, command.OccurrenceRef, command.OccurredAtUtc);
        await _repository.AddActAsync(act, cancellationToken).ConfigureAwait(false);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
