// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

// #5605 — the Student workspace's «coming up in your disciplines» widget (docs/ui/pages/workspace/spec.md
// → Upcoming widget). Slot-projected discovery, filtered by the student's own disciplines.
public interface IWorkspaceUpcomingSource
{
    Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken);
}

internal sealed class WorkspaceUpcomingSource : IWorkspaceUpcomingSource
{
    internal const int MaxItems = 3;
    internal static readonly TimeSpan Window = TimeSpan.FromDays(14);

    private readonly IStudentClient _students;
    private readonly DiscoveryFeedSource _discovery;
    private readonly TimeProvider _clock;
    private readonly ILogger<WorkspaceUpcomingSource> _logger;

    public WorkspaceUpcomingSource(
        IStudentClient students,
        DiscoveryFeedSource discovery,
        TimeProvider clock,
        ILogger<WorkspaceUpcomingSource> logger)
    {
        _students = students;
        _discovery = discovery;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken)
    {
        try
        {
            var profile = await _students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);

            // An EMPTY discipline filter means UNFILTERED to GetPublicOpenSlotsQuery (it also backs the
            // followed cells), so a student with no disciplines must stop here — otherwise every class
            // on the platform would appear under a heading promising the student's own.
            if (profile is null || profile.DisciplinePreferences.Count == 0)
                return [];

            var now = _clock.GetUtcNow();
            var slots = await _discovery
                .GetAsync(now, now + Window, cancellationToken, disciplineFilter: profile.DisciplinePreferences, viewerTenantId: viewerTenantId)
                .ConfigureAwait(false);

            return [.. slots.Where(s => s.StartUtc >= now).OrderBy(s => s.StartUtc).Take(MaxItems)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A launcher must not fail because a preview did — the widget degrades to its empty line.
            _logger.LogWarning(ex, "Workspace upcoming widget failed to load for {ActorId}", actorId.Value);
            return [];
        }
    }
}
