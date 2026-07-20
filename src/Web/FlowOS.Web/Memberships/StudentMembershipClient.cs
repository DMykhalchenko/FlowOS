using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

public sealed record StudioMembershipDto(
    Guid TenantId,
    string TenantName,
    MembershipDto Membership);

public interface IStudentMembershipClient
{
    // Cross-tenant by design (#2017) — a student's memberships span studios (mirrors the
    // student feed, DEC-031/033). One active membership per studio at most.
    Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken);
}

public sealed class StudentMembershipClient : IStudentMembershipClient
{
    private readonly GetClientMembershipsAcrossTenantsQueryHandler _handler;
    private readonly ITenantRepository _tenants;
    private readonly StudioTime _studioTime;

    public StudentMembershipClient(GetClientMembershipsAcrossTenantsQueryHandler handler, ITenantRepository tenants, StudioTime studioTime)
    {
        _handler = handler;
        _tenants = tenants;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var clientId = new MembershipClientId(userId);
        var memberships = await _handler.HandleAsync(
            new GetClientMembershipsAcrossTenantsQuery(clientId, DateOnly.FromDateTime(_studioTime.Today)), cancellationToken).ConfigureAwait(false);

        // #3090 — the aggregate's IsValidOn verdict, not the stale Status string. A past-ValidUntil or
        // fully-spent membership is not one the student can still use, so it is not listed as one they hold
        // — the same truth TryConsumeVisit enforces when the money is actually drawn.
        var active = memberships.Where(m => m.IsCurrentlyValid).ToList();
        var result = new List<StudioMembershipDto>(active.Count);
        foreach (var m in active)
        {
            var tenant = await _tenants.FindAsync(new TenantId(m.TenantId), cancellationToken).ConfigureAwait(false);
            result.Add(new StudioMembershipDto(
                m.TenantId,
                tenant?.Name ?? string.Empty,
                new MembershipDto(m.Id, m.ClientId, m.PlanName, m.RemainingVisits, m.Status, m.ValidFrom, m.ValidUntil)));
        }
        return result;
    }
}
