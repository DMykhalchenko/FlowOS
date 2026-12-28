// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// StudioToday (#3066): see GetActiveMembershipQuery — expiry is a question about the studio's calendar day.
public sealed record ConsumeVisitCommand(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid AttendanceId,
    Guid BookingId,
    DateOnly StudioToday,
    MembershipClientId? VisitorClientId = null);

public sealed class ConsumeVisitHandler
{
    private readonly IMembershipRepository _repository;
    public ConsumeVisitHandler(IMembershipRepository repository) => _repository = repository;

    public Task<MembershipDto> HandleAsync(ConsumeVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("membership.not_found");
            membership.TryConsumeVisit(command.AttendanceId, command.BookingId, command.StudioToday, DateTimeOffset.UtcNow, command.VisitorClientId);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return MembershipDto.From(membership);
        });
}
