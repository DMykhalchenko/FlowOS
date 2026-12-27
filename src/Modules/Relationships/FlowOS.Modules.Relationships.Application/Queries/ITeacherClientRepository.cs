// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record ClientRelationshipSummary(
    PlatformActorId ClientActorId,
    string? DisplayLabel,
    bool Hidden,
    DateTimeOffset RelationshipStartedAt,
    DateTimeOffset LastActAt,
    int ActCount,
    // The occurrence of the latest act. The chain row carries no tenant (INV-REL-003/005); a reader that wants the studio of a class resolves it from this reference at display (DEC-278).
    Guid? LastOccurrenceRef = null);

public interface ITeacherClientRepository
{
    // Idempotency check for the unique (TeacherId, ClientActorId, OccurrenceRef) pair — the composing
    // handler checks before appending rather than relying on a caught DB exception (DEC-097).
    Task<bool> ActExistsAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, Guid occurrenceRef, CancellationToken cancellationToken);

    // #10290 — whether the pair has any act at all: the «attended a class of theirs» half of IPractitionerStudentFact.
    Task<bool> AnyActAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken);

    // #12907 — how many classes of this teacher the person attended and when the last was; the student's own «Відвідування».
    Task<(int Count, DateTimeOffset? LastAt)> GetActSummaryAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken);

    /// <summary>Every act of the teacher: whose it is, the occurrence it came from and when it was recorded — that is the seal, not the class (#13617).</summary>
    Task<IReadOnlyList<TeacherClientActRef>> ListActsByTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    // #13592 — the classes behind the act count: the occurrence of every act of the pair, for the teacher's «Відвідування» of one student.
    Task<IReadOnlyList<Guid>> ListActOccurrencesAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken);

    Task AddActAsync(TeacherClientAct act, CancellationToken cancellationToken);

    Task<TeacherClientProfile?> FindProfileAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken);

    // #7481 — every teacher's profile of one person, for the scrub that follows the erasure of a studio's client (INV-REL-004).
    Task<IReadOnlyList<TeacherClientProfile>> FindProfilesByClientActorAsync(PlatformActorId clientActorId, CancellationToken cancellationToken);

    Task AddProfileAsync(TeacherClientProfile profile, CancellationToken cancellationToken);

    // The derived read (DEC-097) — groups the append-only chain by client, joined with the profile's
    // label/Hidden preference. No stored relationship state; this IS the relationship.
    Task<IReadOnlyList<ClientRelationshipSummary>> GetClientRelationshipsForTeacherAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record TeacherClientActRef(PlatformActorId ClientActorId, Guid OccurrenceRef, DateTimeOffset RecordedAtUtc);
