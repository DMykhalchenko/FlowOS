// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// What one teacher did with one request of a space (D52-X63c, #12156): «Відгукнутися» or «Не цікаво». One row per (request, teacher) —
// that is what gives «Відгукнулись · N» and stops a second response; a unique index holds it, the command checks first. It belongs to the
// space of the request (ITenantOwned), and its own aggregate, so many teachers answering one request never contend on one row.
//
// A teacher who dismissed may still respond (they changed their mind); one who responded cannot take it back as «не цікаво» — the space
// already sees them, and the conversation is open.
public sealed class TeacherSeekResponse : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TeacherSeekResponseId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public TeacherSeekRequestId RequestId { get; private set; }
    public PlatformActorId TeacherId { get; private set; }
    public TeacherSeekResponseKind Kind { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private TeacherSeekResponse() { }

    public static TeacherSeekResponse Respond(TeacherSeekRequest request, PlatformActorId teacher, DateTimeOffset now)
    {
        EnsureAnswerable(request, now);

        var response = New(request, teacher, TeacherSeekResponseKind.Responded, now);
        response._domainEvents.Add(new TeacherSeekResponded(request.Id, request.TenantId, teacher, now));
        return response;
    }

    public static TeacherSeekResponse Dismiss(TeacherSeekRequest request, PlatformActorId teacher, DateTimeOffset now)
    {
        EnsureAnswerable(request, now);
        return New(request, teacher, TeacherSeekResponseKind.Dismissed, now);
    }

    // A teacher who first dismissed and now responds.
    public void RespondAfterDismiss(TeacherSeekRequest request, DateTimeOffset now)
    {
        EnsureAnswerable(request, now);
        if (Kind != TeacherSeekResponseKind.Dismissed)
            throw new InvalidOperationException("relationships.teacher_seek_already_answered");

        Kind = TeacherSeekResponseKind.Responded;
        AtUtc = now;
        _domainEvents.Add(new TeacherSeekResponded(RequestId, TenantId, TeacherId, now));
    }

    private static TeacherSeekResponse New(
        TeacherSeekRequest request, PlatformActorId teacher, TeacherSeekResponseKind kind, DateTimeOffset now) => new()
        {
            Id = TeacherSeekResponseId.New(),
            TenantId = request.TenantId,
            RequestId = request.Id,
            TeacherId = teacher,
            Kind = kind,
            AtUtc = now,
        };

    private static void EnsureAnswerable(TeacherSeekRequest request, DateTimeOffset now)
    {
        if (!request.IsOpenAt(now))
            throw new InvalidOperationException("relationships.teacher_seek_not_open");
    }
}
