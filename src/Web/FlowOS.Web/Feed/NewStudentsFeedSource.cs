// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Учні» — teacher's most-recently-established student edges, hydrated with practitioner profiles.
// Returns a flat list ordered newest-first (EstablishedAt desc).
// Each student profile is fetched individually; acceptable at MVP scale (Take = 20).
internal sealed class NewStudentsFeedSource
{
    // #3586 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. This source loads on the same
    // circuit as the rest of /me/feed, so its two handlers' reads would race the page's own queries on
    // the one Scoped DbContext — the shape that produced #3396. The two dependencies that remain in the
    // constructor are not circuit-lifetime: IPersonAvatarClient resolves its own child scope per
    // operation (#2666), and IDisciplineTaxonomyReader is AddSingleton over an in-memory taxonomy.
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public NewStudentsFeedSource(
        IPersonAvatarClient personAvatar,
        IDisciplineTaxonomyReader taxonomy,
        IServiceScopeFactory scopeFactory,
        IStringLocalizer<PublicResource> localizer)
    {
        _localizer = localizer;
        _personAvatar = personAvatar;
        _taxonomy = taxonomy;
        _scopeFactory = scopeFactory;
    }

    internal static string StudentName(string? profileName, IStringLocalizer<PublicResource> localizer) =>
        string.IsNullOrWhiteSpace(profileName) ? localizer["NewStudents.UnknownStudent"].Value : profileName;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014): the edge read and
        // the per-student profile reads below are one logical cell build, and the profile loop reads
        // through the same context the edges came from.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var edgeHandler = scope.ServiceProvider.GetRequiredService<GetNewStudentsForTeacherHandler>();

        var edges = await edgeHandler
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacherId), cancellationToken)
            .ConfigureAwait(false);

        if (edges.Count == 0)
            return [];

        var profileHandler = scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>();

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
            var profile = await profileHandler
                .HandleAsync(new GetOwnPractitionerProfileQuery(edge.StudentId), cancellationToken)
                .ConfigureAwait(false);

            // A student with no profile name reads «Невідомий учень», never a slice of their id (#6721, owner: a readable name everywhere).
            var displayName = StudentName(profile?.DisplayName, _localizer);
            var primary = profile?.Disciplines.Count > 0 ? profile.Disciplines[0] : null;

            items.Add(new NewStudentFeedItem(
                edge.StudentId.Value,
                displayName,
                primary is null ? null : DisciplineDisplayName.Resolve(primary.Name, taxonomyEntries),
                primary?.Element,
                faces.GetValueOrDefault(edge.StudentId.Value),
                edge.EstablishedAt,
                edge.IsChannelOpen));
        }

        return items;
    }
}
