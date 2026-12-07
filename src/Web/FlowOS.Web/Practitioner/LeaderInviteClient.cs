// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// «Запросити викладача» of «Ведучі» (#9352, boards LeadersInviteSheet, DeskLeadersInvite; the design chat 03.11): where a space offers collaboration to a person who ALREADY has a FlowOS account.
public enum TeacherInviteState
{
    // The studio may invite them.
    Invitable,

    // An invitation is out and waits for an answer: «запрошено · чекає».
    Pending,

    // They already lead in this space: «веде у вас», no button.
    Ours,
}

// A person in the search of the invitation. `AvatarRef` is the person's face (null → the letter), `CollaborationId` is the standing with this space when there is one — what the card of an invited teacher withdraws.
public sealed record TeacherInviteRow(
    Guid ProfileId,
    Guid ActorId,
    string DisplayName,
    string? AvatarRef,
    IReadOnlyList<string> Disciplines,
    string? City,
    TeacherInviteState State,
    Guid? CollaborationId = null,
    DateTimeOffset? InvitedAtUtc = null,
    // #9444 — the teacher's public page (`/p/{Slug}`), for the link «Профіль викладача ›» of a request's sheet; set only for a request.
    string? Slug = null);

public static class LeaderInviteRules
{
    // «Invited» is an invitation still unanswered (either side asked), «Active» and «Paused» are a person who leads here; every other end of a collaboration (declined, withdrawn, ended) leaves them invitable again.
    public static TeacherInviteState StateOf(CollaborationStatus? standing) => standing switch
    {
        CollaborationStatus.Invited => TeacherInviteState.Pending,
        CollaborationStatus.Active or CollaborationStatus.Paused => TeacherInviteState.Ours,
        _ => TeacherInviteState.Invitable,
    };

    // The line a row carries: the disciplines, and the city after them. Neutral facts only — «веде N занять» is not one (D52-N7).
    // D52-H2: a row does not grow with its data — at most two disciplines, then «+N» («Hatha, Iyengar · +12»); the full list is in the person's card.
    public const int CaptionDisciplines = 2;

    public static string Caption(TeacherInviteRow row)
    {
        var disciplines = row.Disciplines.Count == 0 ? null : ListCaption.Capped(row.Disciplines, CaptionDisciplines);
        return string.Join(" · ", new[] { disciplines, row.City }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}

public interface ILeaderInviteClient
{
    // With no query: the teachers whose practices the space welcomes. With one: the name is searched among ALL (the catalogue's rule — a teacher with a public page only). A person the space already works with carries its state.
    Task<IReadOnlyList<TeacherInviteRow>> SearchAsync(TenantId tenantId, string? query, CancellationToken cancellationToken);

    // The invitations this space sent that wait for an answer — the rows «запрошення надіслано · чекає» of «Викладачі».
    Task<IReadOnlyList<TeacherInviteRow>> GetInvitedAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The requests teachers sent THIS space (from «Знайти простір»): the rows of the section «Запити від викладачів» of «Ведучі» (#9444). The mirror of GetInvitedAsync — an invitation the space sent is not here.
    Task<IReadOnlyList<TeacherInviteRow>> GetRequestsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Only the space answers a request (DEC-129); `answeredBy` is the CALLER's own identities and the aggregate refuses the other side.
    Task AnswerRequestAsync(Guid collaborationId, bool accept, CollaborationParty answeredBy, CancellationToken cancellationToken);

    // `invitedBy` is the CALLER's own identities (CollaborationPartyResolver.From(user)): StudioCollaboration.Invite decides which side that makes them, and refuses the owner inviting themself only when it sees both their actor id and the tenant.
    Task InviteAsync(TenantId tenantId, CollaborationParty invitedBy, Guid profileId, Guid actorId, CancellationToken cancellationToken);

    // From the card of an invited teacher, never from the search; only the side that sent it may take it back (the aggregate's own rule).
    Task WithdrawAsync(Guid collaborationId, CollaborationParty withdrawnBy, CancellationToken cancellationToken);

    // «Відгукнулись · N» under the open «Шукаємо викладача» of «Ведучі» (D52-X63c, #12156): the teachers who answered one request, oldest first, each with the same state the search of the
    // invitation gives them — «Запросити» for a person the space may invite, none for one who already leads here. Only the owner or an administrator reads it (the handler checks).
    Task<IReadOnlyList<TeacherInviteRow>> GetSeekRespondersAsync(PlatformActorId actor, TenantId tenantId, TeacherSeekRequestId request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

// ADR-0014: every operation opens its own child scope, so this never races a sibling on the circuit's DbContext.
public sealed class LeaderInviteClient : ILeaderInviteClient
{
    private const int SearchLimit = 20;

    private readonly IServiceScopeFactory _scopeFactory;

    public LeaderInviteClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    // The row shows the name a person reads («Інь-йога»), not the catalogue key; a key the catalogue does not know stays as it is.
    private static string Label(IServiceProvider services, string discipline) =>
        FlowOS.Web.Localization.DisciplineDisplayName.Resolve(discipline, services.GetRequiredService<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>().GetAll());

    public async Task<IReadOnlyList<TeacherInviteRow>> SearchAsync(TenantId tenantId, string? query, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var name = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        IReadOnlyList<string>? disciplines = null;
        if (name is null)
        {
            // A space that has declared nothing welcomes nothing here: with no query and no question to answer, the whole platform would be a directory, not an offer (the same rule as the cell «Практики»).
            disciplines = await services.GetRequiredService<IStudioSettingsClient>().GetDisciplinesWelcomedAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (disciplines.Count == 0)
                return [];
        }

        var found = await services.GetRequiredService<SearchPractitionersHandler>()
            .HandleAsync(new SearchPractitionersQuery(disciplines, null, SearchLimit, 0, null, name), cancellationToken)
            .ConfigureAwait(false);
        if (found.Count == 0)
            return [];

        var standing = await StandingsAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var faces = await services.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. found.Select(f => new PlatformActorId(f.ActorId))], cancellationToken).ConfigureAwait(false);

        return
        [
            .. found.Select(f =>
            {
                standing.TryGetValue(f.ActorId, out var c);
                return new TeacherInviteRow(
                    f.ProfileId, f.ActorId, f.DisplayName,
                    faces.GetValueOrDefault(f.ActorId),
                    [.. f.Disciplines.Select(d => Label(services, d.Name))],
                    f.City,
                    LeaderInviteRules.StateOf(c?.Status),
                    c?.Id.Value);
            }),
        ];
    }

    public async Task<IReadOnlyList<TeacherInviteRow>> GetInvitedAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        // Invitations THIS space sent: an invitation the person sent (a request for space) is answered on its own surface, not here.
        var standing = await StandingsAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var invited = standing.Values.Where(c => c.Status == CollaborationStatus.Invited && c.InitiatedBy != CollaborationPartyRole.Practitioner).ToList();
        if (invited.Count == 0)
            return [];

        var actors = invited.Select(c => c.PractitionerActorId).Distinct().ToList();
        var profiles = await services.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery(actors), cancellationToken).ConfigureAwait(false);
        var byActor = profiles.ToDictionary(p => p.ActorId);
        var faces = await services.GetRequiredService<IPersonAvatarClient>().GetManyAsync(actors, cancellationToken).ConfigureAwait(false);

        return
        [
            .. invited
                .Where(c => byActor.ContainsKey(c.PractitionerActorId.Value))
                .Select(c =>
                {
                    var p = byActor[c.PractitionerActorId.Value];
                    return new TeacherInviteRow(
                        p.Id, p.ActorId, p.DisplayName, faces.GetValueOrDefault(p.ActorId),
                        [.. p.Disciplines.Select(d => Label(services, d.Name))], p.Location, TeacherInviteState.Pending, c.Id.Value, c.InvitedAt);
                })
                .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    public async Task<IReadOnlyList<TeacherInviteRow>> GetRequestsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var requests = (await StandingsAsync(services, tenantId, cancellationToken).ConfigureAwait(false)).Values
            .Where(c => c.Status == CollaborationStatus.Invited && c.InitiatedBy == CollaborationPartyRole.Practitioner)
            .ToList();
        if (requests.Count == 0)
            return [];

        var actors = requests.Select(c => c.PractitionerActorId).Distinct().ToList();
        var profiles = await services.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery(actors), cancellationToken).ConfigureAwait(false);
        var byActor = profiles.ToDictionary(p => p.ActorId);
        var faces = await services.GetRequiredService<IPersonAvatarClient>().GetManyAsync(actors, cancellationToken).ConfigureAwait(false);

        return
        [
            .. requests
                .Where(c => byActor.ContainsKey(c.PractitionerActorId.Value))
                .Select(c =>
                {
                    var p = byActor[c.PractitionerActorId.Value];
                    return new TeacherInviteRow(
                        p.Id, p.ActorId, p.DisplayName, faces.GetValueOrDefault(p.ActorId),
                        [.. p.Disciplines.Select(d => Label(services, d.Name))], p.Location, TeacherInviteState.Pending, c.Id.Value, c.InvitedAt, p.Slug);
                })
                .OrderBy(r => r.InvitedAtUtc),
        ];
    }

    public async Task AnswerRequestAsync(Guid collaborationId, bool accept, CollaborationParty answeredBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<ICollaborationClient>();
        if (accept)
            await client.AcceptAsync(new CollaborationId(collaborationId), answeredBy, cancellationToken).ConfigureAwait(false);
        else
            await client.DeclineAsync(new CollaborationId(collaborationId), answeredBy, cancellationToken).ConfigureAwait(false);
    }

    public async Task InviteAsync(TenantId tenantId, CollaborationParty invitedBy, Guid profileId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICollaborationClient>()
            .InviteAsync(tenantId, new PlatformActorId(actorId), new PractitionerProfileId(profileId), invitedBy, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task WithdrawAsync(Guid collaborationId, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICollaborationClient>()
            .WithdrawAsync(new CollaborationId(collaborationId), withdrawnBy, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TeacherInviteRow>> GetSeekRespondersAsync(PlatformActorId actor, TenantId tenantId, TeacherSeekRequestId request, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var actors = await services.GetRequiredService<GetTeacherSeekRespondersHandler>()
            .HandleAsync(new GetTeacherSeekRespondersQuery(actor, tenantId, request), cancellationToken).ConfigureAwait(false);
        if (actors.Count == 0)
            return [];

        var profiles = await services.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery(actors), cancellationToken).ConfigureAwait(false);
        var byActor = profiles.ToDictionary(p => p.ActorId);
        var standing = await StandingsAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var faces = await services.GetRequiredService<IPersonAvatarClient>().GetManyAsync(actors, cancellationToken).ConfigureAwait(false);

        // A teacher with no readable profile is not drawn: a row nobody can open is not an answer.
        return
        [
            .. actors
                .Where(a => byActor.ContainsKey(a.Value))
                .Select(a =>
                {
                    var p = byActor[a.Value];
                    standing.TryGetValue(a.Value, out var c);
                    return new TeacherInviteRow(
                        p.Id, p.ActorId, p.DisplayName, faces.GetValueOrDefault(p.ActorId),
                        [.. p.Disciplines.Select(d => Label(services, d.Name))], p.Location, LeaderInviteRules.StateOf(c?.Status), c?.Id.Value, Slug: p.Slug);
                }),
        ];
    }

    private static async Task<Dictionary<Guid, StudioCollaboration>> StandingsAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        // The newest row of a person decides: a declined invitation followed by a new one is pending, not declined.
        var rows = await services.GetRequiredService<IStudioCollaborationRepository>().GetByTenantAsync(tenantId, 0, int.MaxValue, cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(c => c.PractitionerActorId.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.InvitedAt).First());
    }
}
