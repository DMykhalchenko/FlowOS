using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;

namespace FlowOS.Web.Feed;

// «Нові учні» — teacher's most-recently-established student edges, hydrated with practitioner profiles.
// Returns a flat list ordered newest-first (EstablishedAt desc).
// Each student profile is fetched individually; acceptable at MVP scale (Take = 20).
internal sealed class NewStudentsFeedSource
{
    private readonly GetNewStudentsForTeacherHandler _edges;
    private readonly GetOwnPractitionerProfileHandler _profiles;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public NewStudentsFeedSource(
        GetNewStudentsForTeacherHandler edges,
        GetOwnPractitionerProfileHandler profiles,
        IPersonAvatarClient personAvatar,
        IDisciplineTaxonomyReader taxonomy)
    {
        _edges = edges;
        _profiles = profiles;
        _personAvatar = personAvatar;
        _taxonomy = taxonomy;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        var edges = await _edges
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacherId), cancellationToken)
            .ConfigureAwait(false);

        if (edges.Count == 0)
            return [];

        // #2681 — the face of a new student, in one call for the whole cell.
        //
        // It used to be read off a PRACTITIONER profile — which is why a new student never had one: a student
        // has no practitioner profile, so `profile?.AvatarRef` was null for exactly the people this cell is
        // about. The avatar was never the role's; it is the person's, and the person is who this row shows.
        var faces = await _personAvatar
            .GetManyAsync([.. edges.Select(e => e.StudentId)], cancellationToken)
            .ConfigureAwait(false);

        var taxonomyEntries = _taxonomy.GetAll();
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
                primary is null ? null : DisciplineDisplayName.Resolve(primary.Name, taxonomyEntries),
                primary?.Element,
                faces.GetValueOrDefault(edge.StudentId.Value),
                edge.EstablishedAt));
        }

        return items;
    }
}
