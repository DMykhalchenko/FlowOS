using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

public sealed record StudioMembershipDto(
    Guid TenantId,
    string TenantName,
    MembershipDto Membership);

public interface IStudentMembershipClient
{
    // Cross-tenant by design (#2017) — a student's memberships span studios (mirrors the
    // student feed, DEC-031/033).
    //
    // #3744 — this said "One active membership per studio at most". That was never true: the
    // (TenantId, ClientId) index is not unique, a client may legitimately hold several at once, and the
    // 2026-07-20 owner ruling exists precisely to decide WHICH ONE consumption draws from. The
    // implementation below was already correct — it returns every valid membership, one entry per
    // membership — so the comment described a constraint the code did not rely on and the schema did not
    // enforce. Corrected rather than deleted, because a reader who believed it would collapse these
    // entries into one on the next UI pass.
    Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken);
}

public sealed class StudentMembershipClient : IStudentMembershipClient
{
    // ADR-0014 (#2454/#3149): each operation resolves its handler/repository from a fresh DI child scope
    // instead of constructor-injecting them, so overlapping calls on the same Blazor circuit never share
    // (and race on) the one circuit-scoped DbContext — the #2453 hazard. StudioTime is a singleton and safe
    // either way; resolved from the same scope for uniformity.
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentMembershipClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenants = sp.GetRequiredService<ITenantRepository>();

        var clientId = new MembershipClientId(userId);
        var memberships = await sp.GetRequiredService<GetClientMembershipsAcrossTenantsQueryHandler>().HandleAsync(
            new GetClientMembershipsAcrossTenantsQuery(clientId, DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today)), cancellationToken).ConfigureAwait(false);

        // #3090 — the aggregate's IsValidOn verdict, not the stale Status string. A past-ValidUntil or
        // fully-spent membership is not one the student can still use, so it is not listed as one they hold
        // — the same truth TryConsumeVisit enforces when the money is actually drawn.
        var active = memberships.Where(m => m.IsCurrentlyValid).ToList();
        var result = new List<StudioMembershipDto>(active.Count);
        foreach (var m in active)
        {
            var tenant = await tenants.FindAsync(new TenantId(m.TenantId), cancellationToken).ConfigureAwait(false);
            result.Add(new StudioMembershipDto(
                m.TenantId,
                tenant?.Name ?? string.Empty,
                new MembershipDto(m.Id, m.ClientId, m.PlanName, m.RemainingVisits, m.Status, m.ValidFrom, m.ValidUntil)));
        }
        return result;
    }
}
