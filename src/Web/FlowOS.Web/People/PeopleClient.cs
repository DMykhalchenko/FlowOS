// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// «Люди» (#6950) — the teacher lens. Keyed only by the acting teacher's PlatformActorId (PEOPLE-001); the
// Space and Student lenses join this interface as they are built.
public interface IPeopleClient
{
    Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken);

    // PEOPLE-004: every action delegates to the handler of the aggregate that owns the row. Before it does, the
    // action is checked against what the server currently allows for that person; anything else is refused with
    // people.action_not_available.
    Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope, like
// FollowClient/ClientRelationshipsClient, so the list racing a settings-ring neighbour never shares (and races
// on) the one circuit-scoped DbContext.
public sealed class PeopleClient : IPeopleClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PeopleClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var people = await LoadComposedAsync(sp, teacherId, cancellationToken).ConfigureAwait(false);
        var counts = new PeopleCountsDto(
            people.Count(p => p.Relations.HasFlag(PersonRelation.Client)),
            people.Count(p => p.Relations.HasFlag(PersonRelation.Student)),
            people.Count(p => p.Relations.HasFlag(PersonRelation.Follower)),
            people.Count(p => p.IsHidden),
            people.Count(p => p.IsBlocked));

        var matching = people
            .Where(p => Matches(p, query))
            .OrderByDescending(p => p.LastActAt ?? p.Since ?? DateTimeOffset.MinValue)
            .ThenBy(p => p.ActorId.Value)
            .ToList();

        var page = matching.Skip(Math.Max(0, query.Skip)).Take(Math.Max(1, query.Take)).ToList();
        var rows = await ResolveNamesAsync(sp, page, cancellationToken).ConfigureAwait(false);
        return new PeoplePageDto(rows, matching.Count, counts);
    }

    public async Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // The menu is drawn from a snapshot, and a request can arrive that no menu ever offered. Recompute what
        // THIS person allows right now and refuse anything outside it, so the only thing standing between a
        // stale or forged call and a handler is not "whatever that handler happens to check" (BlockFollower on a
        // non-follower would otherwise create a FollowBlock for anyone).
        var current = (await LoadComposedAsync(sp, teacherId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(p => p.ActorId == personId);
        if (current is null || !current.Actions.Contains(action))
            throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);

        switch (action)
        {
            case PersonAction.Hide:
            case PersonAction.Show:
                await sp.GetRequiredService<SetTeacherClientVisibilityHandler>()
                    .HandleAsync(new SetTeacherClientVisibilityCommand(teacherId, personId, action == PersonAction.Hide), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.BlockFollower:
                await sp.GetRequiredService<BlockFollowerHandler>()
                    .HandleAsync(new BlockFollowerCommand(teacherId, personId), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.UnblockFollower:
                await sp.GetRequiredService<UnblockFollowerHandler>()
                    .HandleAsync(new UnblockFollowerCommand(teacherId, personId), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.SeverStudent:
                await sp.GetRequiredService<SeverTeacherEdgeHandler>()
                    .HandleAsync(new SeverTeacherEdgeCommand(teacherId, personId), cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);
        }
    }

    private static async Task<IReadOnlyList<PersonRowDto>> LoadComposedAsync(
        IServiceProvider sp, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        var clients = await sp.GetRequiredService<GetClientRelationshipsForTeacherHandler>()
            .HandleAsync(new GetClientRelationshipsForTeacherQuery(teacherId, IncludeHidden: true), cancellationToken).ConfigureAwait(false);
        // Edge facts (since, channel) come from the «Учні» feed's own query. It applies no filter beyond the
        // teacher and a Take (EfEdgeRepository.GetRecentStudentsForTeacherAsync), so int.MaxValue returns every
        // edge — this is the management list, not a feed window.
        var students = await sp.GetRequiredService<GetNewStudentsForTeacherHandler>()
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacherId, int.MaxValue), cancellationToken).ConfigureAwait(false);
        var followers = await sp.GetRequiredService<GetFollowersHandler>()
            .HandleAsync(new GetFollowersQuery(teacherId), cancellationToken).ConfigureAwait(false);
        var blocked = await sp.GetRequiredService<IEdgeRepository>()
            .GetBlockedByActorAsync(teacherId, cancellationToken).ConfigureAwait(false);

        return Compose(clients, students, followers, blocked);
    }

    // One row per PlatformActorId (a person both client and student of the same teacher is ONE row with two
    // relation flags, merged in the view only — DEC-097 ruling 5). A FollowBlock whose FollowEdge is gone
    // still yields a row, so a blocked actor who unfollowed can be found and unblocked.
    internal static IReadOnlyList<PersonRowDto> Compose(
        IReadOnlyList<ClientRelationshipSummary> clients,
        IReadOnlyList<RecentStudentEdge> students,
        IReadOnlyList<PlatformActorId> followers,
        IReadOnlyList<PlatformActorId> blocked)
    {
        var byId = new Dictionary<Guid, Accumulator>();
        Accumulator For(PlatformActorId id)
        {
            if (!byId.TryGetValue(id.Value, out var acc)) byId[id.Value] = acc = new Accumulator(id);
            return acc;
        }

        foreach (var c in clients)
        {
            var a = For(c.ClientActorId);
            a.Relations |= PersonRelation.Client;
            a.Label = c.DisplayLabel;
            a.IsHidden = c.Hidden;
            a.ActCount = c.ActCount;
            a.Since = Earlier(a.Since, c.RelationshipStartedAt);
            a.LastActAt = c.LastActAt;
        }

        foreach (var s in students)
        {
            var a = For(s.StudentId);
            a.Relations |= PersonRelation.Student;
            a.ChannelOpen = s.IsChannelOpen;
            a.Since = Earlier(a.Since, s.EstablishedAt);
        }

        foreach (var f in followers)
            For(f).Relations |= PersonRelation.Follower;

        foreach (var b in blocked)
            For(b).IsBlocked = true;

        return [.. byId.Values.Select(a => a.ToRow())];
    }

    private static bool Matches(PersonRowDto p, PeopleQuery q) => q.State switch
    {
        PeopleStateFilter.Hidden => p.IsHidden,
        PeopleStateFilter.Blocked => p.IsBlocked,
        _ => q.Relation switch
        {
            PeopleRelationFilter.Clients => p.Relations.HasFlag(PersonRelation.Client),
            PeopleRelationFilter.Students => p.Relations.HasFlag(PersonRelation.Student),
            _ => p.Relations.HasFlag(PersonRelation.Follower),
        },
    };

    private static DateTimeOffset? Earlier(DateTimeOffset? current, DateTimeOffset candidate) =>
        current is { } c && c <= candidate ? c : candidate;

    // Names only for the page being drawn, never the whole list (the follower surface this replaces resolved
    // one profile per follower, per load). Per PEOPLE-003 each row takes its name from its own source: a student
    // from StudentProfile, then the teacher's private chain label, then — for a follower — whichever profile the
    // follower holds.
    private static async Task<IReadOnlyList<PersonRowDto>> ResolveNamesAsync(
        IServiceProvider sp, IReadOnlyList<PersonRowDto> page, CancellationToken cancellationToken)
    {
        if (page.Count == 0) return [];

        var students = sp.GetRequiredService<IStudentClient>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. page.Select(p => p.ActorId)], cancellationToken).ConfigureAwait(false);

        var rows = new List<PersonRowDto>(page.Count);
        foreach (var p in page)
        {
            // A blocked actor with no relation left (they unfollowed) is named like a follower: the teacher has to
            // be able to tell whom they are unblocking.
            var needsProfile = p.Relations.HasFlag(PersonRelation.Student)
                || (string.IsNullOrWhiteSpace(p.DisplayName)
                    && (p.Relations.HasFlag(PersonRelation.Follower) || p.Relations == PersonRelation.None));
            var studentName = needsProfile
                ? (await students.GetOwnProfileAsync(p.ActorId, cancellationToken).ConfigureAwait(false))?.DisplayName
                : null;

            var name = p.Relations.HasFlag(PersonRelation.Student) && !string.IsNullOrWhiteSpace(studentName)
                ? studentName
                : p.DisplayName;
            if (string.IsNullOrWhiteSpace(name) && needsProfile)
            {
                name = !string.IsNullOrWhiteSpace(studentName)
                    ? studentName
                    : (await practitioners.GetOwnProfileAsync(p.ActorId, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
            }

            rows.Add(p with { DisplayName = name, AvatarUrl = faces.GetValueOrDefault(p.ActorId.Value) });
        }

        return rows;
    }

    private sealed class Accumulator(PlatformActorId id)
    {
        public PersonRelation Relations;
        public string? Label;
        public bool IsHidden;
        public bool IsBlocked;
        public bool ChannelOpen;
        public DateTimeOffset? Since;
        public DateTimeOffset? LastActAt;
        public int ActCount;

        public PersonRowDto ToRow()
        {
            var actions = new List<PersonAction>();
            if (Relations.HasFlag(PersonRelation.Client))
                actions.Add(IsHidden ? PersonAction.Show : PersonAction.Hide);
            if (IsBlocked)
                actions.Add(PersonAction.UnblockFollower);
            else if (Relations.HasFlag(PersonRelation.Follower))
                actions.Add(PersonAction.BlockFollower);
            if (Relations.HasFlag(PersonRelation.Student))
                actions.Add(PersonAction.SeverStudent);

            return new PersonRowDto(
                id, Label ?? string.Empty, AvatarUrl: null, Relations, IsHidden, IsBlocked, ChannelOpen,
                Since, LastActAt, ActCount, actions);
        }
    }
}
