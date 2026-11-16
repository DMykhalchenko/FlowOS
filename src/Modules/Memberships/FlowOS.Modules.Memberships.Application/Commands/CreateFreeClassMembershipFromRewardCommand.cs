// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #7400 (DEC-248 item 6) — a free class given by a studio's reward rule is a membership of that many visits. It needs no plan: it takes a name,
// the visits and a window. Idempotent on the reward grant: an outbox redelivery finds the membership it already made and returns false. The
// grant id is stored in the same source column the one-class membership of a cancelled class uses (DEC-405) — a Guid of another aggregate, so
// the two never collide, and the database's one-per-source unique index covers both.
public sealed record CreateFreeClassMembershipFromRewardCommand(
    TenantId TenantId, MembershipClientId ClientId, Guid SourceGrantId, int Visits, DateTimeOffset NowUtc);

public sealed class CreateFreeClassMembershipFromRewardHandler
{
    public const string PlanName = "Безкоштовне заняття";

    // How long the client has to use it. The rule carries no window, so this is a default the owner can change (stated in DEC-248's task, not in
    // its answers). It is the same time a cancelled class's one-class membership gives (DEC-405).
    public static readonly TimeSpan Validity = TimeSpan.FromDays(90);

    private const int ClientMembershipsReadLimit = 500;

    private readonly IMembershipRepository _repository;

    public CreateFreeClassMembershipFromRewardHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(CreateFreeClassMembershipFromRewardCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .GetByClientAsync(command.TenantId, command.ClientId, 0, ClientMembershipsReadLimit, cancellationToken)
            .ConfigureAwait(false);
        if (existing.Any(m => m.SourceBookingId == command.SourceGrantId))
        {
            return false;
        }

        // The class is the owner's own and may be an individual session: a gift that did not cover the owner's one-to-one classes would be a gift
        // the client could not always use.
        var membership = Membership.Create(
            command.TenantId, command.ClientId, PlanName, command.Visits,
            validFrom: command.NowUtc, validUntil: command.NowUtc.Add(Validity),
            purchasedAt: command.NowUtc, coversIndividualSessions: true, sourceBookingId: command.SourceGrantId);
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
