// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>What a person is to the space that may write to them: a teacher the space works with, or a student it has as a client.</summary>
public enum SpaceWriteCandidateKind
{
    Teacher = 1,
    Student = 2,
}

/// <summary>
/// A person a space has a basis to write to, with the name the SPACE knows them by (its own record, not a profile lookup) and, for a client, the e-mail on that record — the picker's LAST fallback, never a name.
/// </summary>
public sealed record SpaceWriteCandidate(PlatformActorId Person, SpaceWriteCandidateKind Kind, string Name, string? Email = null);

/// <summary>
/// The list behind «новий чат» (#9400, board NewChat, D24-I3, DEC-397): every person the space has a basis to write to today, so the picker shows
/// only people the send would accept. The counterpart of <see cref="ITenantWriteBasis"/> and <see cref="ISpaceTeacherWriteBasis"/>, which answer the
/// question for ONE person on every send — this one lists the answer, and the send still asks again. Declared in the kernel so that <c>Conversations</c>
/// reads it without referencing a sibling module; each module answers for the fact it owns (CRM: the linked clients; Practitioner: the active
/// collaborations; Scheduling: the roster rows linked to an account) and the caller merges the answers. A person with no account is never listed (D24-K3).
/// </summary>
public interface ISpaceWriteCandidates
{
    Task<IReadOnlyList<SpaceWriteCandidate>> ListAsync(TenantId space, CancellationToken cancellationToken);
}
