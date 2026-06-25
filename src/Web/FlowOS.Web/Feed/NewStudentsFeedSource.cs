using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// «Нові учні» — teacher's most-recently-established student edges, hydrated with practitioner profiles.
// Returns a flat list ordered newest-first (EstablishedAt desc).
// Each student profile is fetched individually; acceptable at MVP scale (Take = 20).
internal sealed class NewStudentsFeedSource
{
    private readonly GetNewStudentsForTeacherHandler _edges;
    private readonly GetOwnPractitionerProfileHandler _profiles;

    public NewStudentsFeedSource(
        GetNewStudentsForTeacherHandler edges,
        GetOwnPractitionerProfileHandler profiles)
    {
        _edges = edges;
        _profiles = profiles;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        var edges = await _edges
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacherId), cancellationToken)
            .ConfigureAwait(false);

        if (edges.Count == 0)
            return [];

        var items = new List<NewStudentFeedItem>(edges.Count);
        foreach (var edge in edges)
        {
            var profile = await _profiles
                .HandleAsync(new GetOwnPractitionerProfileQuery(edge.StudentId), cancellationToken)
                .ConfigureAwait(false);

            var displayName = profile?.DisplayName ?? edge.StudentId.Value.ToString()[..8];
            var primary = profile?.Disciplines.Count > 0 ? profile.Disciplines[0] : null;

            items.Add(new NewStudentFeedItem(
                edge.StudentId.Value,
                displayName,
                primary?.Name,
                primary?.Element,
                profile?.AvatarRef,
                edge.EstablishedAt));
        }

        return items;
    }
}
