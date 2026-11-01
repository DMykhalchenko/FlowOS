using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakeInstructorInvitationRepository : IInstructorInvitationRepository
{
    private readonly List<InstructorInvitation> _store = [];
    public int SaveChangesCalls { get; private set; }
    public IReadOnlyList<InstructorInvitation> All => _store;

    public Task<InstructorInvitation?> FindAsync(InstructorInvitationId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(i => i.Id == id && i.TenantId == tenantId));

    public Task<InstructorInvitation?> FindByTokenAsync(InstructorInvitationToken token, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(i => i.Token == token));

    public Task<InstructorInvitation?> FindOpenByTargetAsync(
        TenantId tenantId, Guid targetStudioInstructorId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(i => i.TenantId == tenantId
            && i.TargetStudioInstructorId == targetStudioInstructorId
            && i.Status != InstructorInvitationStatus.Accepted));

    public Task<IReadOnlyList<Guid>> GetPendingTargetsAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Guid>>(_store
            .Where(i => i.TenantId == tenantId && i.Status == InstructorInvitationStatus.Pending && i.ExpiresAt > nowUtc)
            .Select(i => i.TargetStudioInstructorId)
            .Distinct()
            .ToList());

    public Task AddAsync(InstructorInvitation invitation, CancellationToken cancellationToken)
    {
        _store.Add(invitation);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalls++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeInstructorInvitationDelivery : FlowOS.Modules.Practitioner.Application.Commands.IInstructorInvitationDelivery
{
    public FlowOS.Modules.Practitioner.Application.Commands.InstructorInvitationDeliveryOutcome Outcome { get; set; }
    public List<(string Phone, string Name, string Link)> Sent { get; } = [];

    public Task<FlowOS.Modules.Practitioner.Application.Commands.InstructorInvitationDeliveryOutcome> SendAsync(
        string phone, string inviteeName, string link, CancellationToken cancellationToken)
    {
        Sent.Add((phone, inviteeName, link));
        return Task.FromResult(Outcome);
    }
}
