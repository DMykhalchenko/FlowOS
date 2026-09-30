using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeTeacherStudentInvitationRepository : ITeacherStudentInvitationRepository
{
    private readonly List<TeacherStudentInvitation> _invitations = [];

    public IReadOnlyList<TeacherStudentInvitation> Invitations => _invitations;
    public int SaveChangesCallCount { get; private set; }

    public Task<TeacherStudentInvitation?> FindByTokenAsync(TeacherInvitationToken token, CancellationToken cancellationToken)
        => Task.FromResult(_invitations.FirstOrDefault(i => i.Token == token));

    public Task<TeacherStudentInvitation?> FindForTeacherAsync(
        PlatformActorId teacherId, TeacherStudentInvitationId id, CancellationToken cancellationToken)
        => Task.FromResult(_invitations.FirstOrDefault(i => i.Id == id && i.TeacherId == teacherId));

    public Task<TeacherStudentInvitation?> FindPendingForContactAsync(
        PlatformActorId teacherId, string normalizedContact, CancellationToken cancellationToken)
        => Task.FromResult(_invitations.FirstOrDefault(i =>
            i.TeacherId == teacherId && i.Status == TeacherStudentInvitationStatus.Pending && i.Contact == normalizedContact));

    public Task<IReadOnlyList<TeacherStudentInvitation>> GetPendingForTeacherAsync(
        PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherStudentInvitation>>(
            [.. _invitations.Where(i => i.TeacherId == teacherId && i.CanBeAccepted(now))]);

    public Task<IReadOnlyList<TeacherStudentInvitation>> GetLapsedHoldingPersonalDataAsync(
        DateTimeOffset cutoff, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherStudentInvitation>>(
            [.. _invitations
                .Where(i => i.Status == TeacherStudentInvitationStatus.Pending
                            && i.ExpiresAt <= cutoff
                            && (i.InviteeName is not null || i.Contact is not null))
                .Take(batchSize)]);

    public Task AddAsync(TeacherStudentInvitation invitation, CancellationToken cancellationToken)
    {
        _invitations.Add(invitation);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
