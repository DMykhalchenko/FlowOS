using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Student;

// One edge the student may still appraise on a finished act, already named for display. Subject is the
// opaque PlatformActorId of the teacher/host; Sentiment is chosen on the page (null = no signal).
public sealed record ReflectionEdgeView(Guid Subject, ActRole EdgeKind, string DisplayName, string About);

// The trust-reflection surface (T3c): the event recap stitched from the scheduling event-detail and the
// self-only pending edges from the Attendance reflection inbox.
public sealed record TrustReflectionViewModel(
    Guid OccurrenceId,
    string Discipline,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string TeacherName,
    int Attendees,
    IReadOnlyList<ReflectionEdgeView> Edges);

public interface ITrustReflectionClient
{
    // Self-only: returns the recap + pending edges for this occurrence, or null when nothing is pending
    // (already appraised, window closed, or the caller was not present).
    Task<TrustReflectionViewModel?> GetAsync(Guid tenantId, Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken);

    Task IssueAsync(Guid tenantId, Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken);
}

public sealed class TrustReflectionClient : ITrustReflectionClient
{
    private readonly GetOccurrencesAwaitingReflectionQueryHandler _inbox;
    private readonly IssueTrustSignalHandler _issue;
    private readonly IEventDetailClient _events;

    public TrustReflectionClient(
        GetOccurrencesAwaitingReflectionQueryHandler inbox,
        IssueTrustSignalHandler issue,
        IEventDetailClient events)
    {
        _inbox = inbox;
        _issue = issue;
        _events = events;
    }

    public async Task<TrustReflectionViewModel?> GetAsync(Guid tenantId, Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
    {
        var pending = await _inbox.HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(new TenantId(tenantId), TrustSubjectRef.From(new PlatformActorId(selfActor)), DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        var occurrence = pending.FirstOrDefault(o => o.OccurrenceId == occurrenceId);
        if (occurrence is null)
            return null;

        var recap = await _events.GetAsync(occurrence.SlotId, cancellationToken).ConfigureAwait(false);
        var teacherName = recap?.InstructorDisplayName ?? string.Empty;
        var studioName = recap?.StudioName ?? string.Empty;

        // Teacher edge → knowledge & practice; Host edge → conditions & safety. Teacher rows first (mockup).
        var edges = occurrence.PendingEdges
            .OrderBy(e => e.EdgeKind == ActRole.Teacher ? 0 : 1)
            .Select(e => e.EdgeKind == ActRole.Teacher
                ? new ReflectionEdgeView(e.Subject, e.EdgeKind, teacherName, "знання й практика")
                : new ReflectionEdgeView(e.Subject, e.EdgeKind, studioName, "умови й безпека"))
            .ToList();

        return new TrustReflectionViewModel(
            occurrence.OccurrenceId,
            recap?.Title ?? string.Empty,
            recap?.StartUtc ?? occurrence.SealedAt,
            recap?.EndUtc ?? occurrence.SealedAt,
            studioName,
            teacherName,
            recap?.Booked ?? 0,
            edges);
    }

    public Task IssueAsync(Guid tenantId, Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
        => _issue.HandleAsync(
            new IssueTrustSignalCommand(
                new TenantId(tenantId),
                new ActOccurrenceId(occurrenceId),
                TrustSubjectRef.From(new PlatformActorId(selfActor)),
                TrustSubjectRef.From(new PlatformActorId(subject)),
                edgeKind,
                sentiment),
            cancellationToken);
}
