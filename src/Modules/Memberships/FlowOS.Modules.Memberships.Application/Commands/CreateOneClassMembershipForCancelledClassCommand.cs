// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-405 (#10302) — the student of a cancelled class keeps what they paid as a membership for exactly one class.
// Idempotent on the booking: an outbox redelivery finds the membership it already made and returns false.
public sealed record CreateOneClassMembershipForCancelledClassCommand(
    TenantId TenantId, MembershipClientId ClientId, Guid SourceBookingId, DateTimeOffset NowUtc);

public sealed class CreateOneClassMembershipForCancelledClassHandler
{
    public const string PlanName = "Абонемент на 1 заняття";

    // The student chooses the class themselves, later; the window is the time they have to do it. Not in the
    // owner's answers to DEC-405, so it is stated there as a default the owner can change.
    public static readonly TimeSpan Validity = TimeSpan.FromDays(90);

    private const int ClientMembershipsReadLimit = 500;

    private readonly IMembershipRepository _repository;

    public CreateOneClassMembershipForCancelledClassHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(CreateOneClassMembershipForCancelledClassCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .GetByClientAsync(command.TenantId, command.ClientId, 0, ClientMembershipsReadLimit, cancellationToken)
            .ConfigureAwait(false);
        if (existing.Any(m => m.SourceBookingId == command.SourceBookingId))
        {
            return false;
        }

        var membership = Membership.Create(
            command.TenantId, command.ClientId, PlanName, visits: 1,
            validFrom: command.NowUtc, validUntil: command.NowUtc.Add(Validity),
            purchasedAt: command.NowUtc, sourceBookingId: command.SourceBookingId);
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
