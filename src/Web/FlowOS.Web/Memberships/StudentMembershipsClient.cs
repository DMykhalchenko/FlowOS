// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

/// <summary>
/// D52-X44 (#11629) — one of the student's own memberships, in the space that issued it. <see cref="IsCurrent"/>, <see cref="IsExpiring"/> and <see cref="HasLapsed"/> are the aggregate's answers for the studio's day
/// (not «Active» in the status column: expiry is derived from <see cref="ValidUntil"/>, never stored, and a reader must not recompute it, #8655); <see cref="IsFinished"/> is a term that is over or a count that is spent.
/// </summary>
public sealed record StudentMembershipView(
    Guid MembershipId,
    Guid TenantId,
    string SpaceName,
    string PlanName,
    int RemainingVisits,
    int TotalVisits,
    bool IsUnlimited,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    bool IsCurrent,
    bool IsExpiring,
    bool HasLapsed,
    bool NotStarted,
    bool IsPaused,
    bool IsFinished,
    // D52-X45 (#6274): where a student goes to use what the membership entitles to — the space's public schedule (/s/{slug}/classes).
    string SpaceSlug = "",
    // D52-X98 (#12978): the areas the plan covers, shown as «Діє на» in the detail panel.
    PlanScope Scope = PlanScopes.Default);

public interface IStudentMembershipsClient
{
    /// <summary>Every membership the person holds in any space, found through the CRM clients linked to their account. The ones that can be used today first.</summary>
    Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh DI child scope (ADR-0014): the screens load this beside other components on one circuit, and overlapping reads must not share a DbContext.
public sealed class StudentMembershipsClient : IStudentMembershipsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentMembershipsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        var inSpaces = await OfSpacesAsync(sp, actorId, today, cancellationToken).ConfigureAwait(false);
        var fromTeachers = await OfTeachersAsync(sp, actorId, today, cancellationToken).ConfigureAwait(false);
        if (fromTeachers.Count == 0)
            return inSpaces;

        // The page's order over both sources: usable today (ends soonest first), then not yet usable, then the finished (latest first).
        var all = inSpaces.Concat(fromTeachers).ToList();
        return
        [
            .. all.Where(r => !r.IsFinished && r.IsCurrent).OrderBy(r => r.ValidUntil).ThenBy(r => r.MembershipId),
            .. all.Where(r => !r.IsFinished && !r.IsCurrent).OrderBy(r => r.ValidFrom).ThenBy(r => r.MembershipId),
            .. all.Where(r => r.IsFinished).OrderByDescending(r => r.ValidUntil).ThenBy(r => r.MembershipId),
        ];
    }

    private static async Task<IReadOnlyList<StudentMembershipView>> OfSpacesAsync(IServiceProvider sp, PlatformActorId actorId, DateOnly today, CancellationToken cancellationToken)
    {
        // A person is a separate CRM client in every space they belong to (#3961), so «mine» is a set of ids, and only the person's own are ever asked for.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var rows = await sp.GetRequiredService<GetMembershipsOfClientsQueryHandler>()
            .HandleAsync(new GetMembershipsOfClientsQuery(actorId, [.. clients.Select(c => new MembershipClientId(c.Id.Value))], today), cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count == 0)
            return [];

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new Dictionary<Guid, (string Name, string Slug)>();
        var result = new List<StudentMembershipView>(rows.Count);
        foreach (var row in rows)
        {
            if (!spaces.TryGetValue(row.TenantId, out var space))
            {
                var tenant = await tenants.FindAsync(new TenantId(row.TenantId), cancellationToken).ConfigureAwait(false);
                space = (tenant?.Name ?? string.Empty, tenant?.Slug ?? string.Empty);
                spaces[row.TenantId] = space;
            }

            var m = row.Membership;
            result.Add(new StudentMembershipView(
                m.Id, row.TenantId, space.Name, m.PlanName, m.RemainingVisits, row.TotalVisits, m.IsUnlimited, m.Status, m.ValidFrom, m.ValidUntil,
                m.IsValidToday == true, m.IsExpiring == true, m.HasLapsed == true, row.NotStarted, row.IsPaused, row.IsFinished, space.Slug, m.Scope));
        }

        return result;
    }

    // #12916 — a teacher's membership is held by the person, not by a space's client: the teacher's name stands where the space's does, and there is no space to open.
    private static async Task<IReadOnlyList<StudentMembershipView>> OfTeachersAsync(IServiceProvider sp, PlatformActorId actorId, DateOnly today, CancellationToken cancellationToken)
    {
        var held = await sp.GetRequiredService<GetTeacherMembershipsHeldQueryHandler>()
            .HandleAsync(new GetTeacherMembershipsHeldQuery(actorId, today), cancellationToken).ConfigureAwait(false);
        if (held.Count == 0)
            return [];

        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var names = new Dictionary<PlatformActorId, string>();
        var result = new List<StudentMembershipView>(held.Count);
        foreach (var m in held)
        {
            if (!names.TryGetValue(m.TeacherId, out var name))
            {
                name = (await practitioners.GetOwnProfileAsync(m.TeacherId, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
                names[m.TeacherId] = name;
            }

            result.Add(new StudentMembershipView(
                m.MembershipId, Guid.Empty, name, m.PlanName, m.RemainingVisits, m.TotalVisits, m.IsUnlimited, m.Status, m.ValidFrom, m.ValidUntil,
                m.IsCurrent, m.IsExpiring, m.HasLapsed, m.NotStarted, m.IsPaused, m.IsFinished, string.Empty, m.Scope));
        }

        return result;
    }
}
