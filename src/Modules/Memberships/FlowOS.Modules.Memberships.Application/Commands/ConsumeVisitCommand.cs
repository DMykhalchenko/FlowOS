using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record ConsumeVisitCommand(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid AttendanceId,
    Guid BookingId);

public sealed class ConsumeVisitHandler
{
    private readonly IMembershipRepository _repository;
    public ConsumeVisitHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<MembershipDto> HandleAsync(ConsumeVisitCommand command, CancellationToken cancellationToken)
    {
        var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.not_found");
        membership.TryConsumeVisit(command.AttendanceId, command.BookingId, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipDto.From(membership);
    }
}
