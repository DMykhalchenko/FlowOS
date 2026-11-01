// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #7443 / DEC-258 D23-L1 — «запрошення надіслано · чекає»: only a pending, unexpired invitation of THIS tenant counts.
public sealed class GetPendingInstructorInvitationsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeInstructorInvitationRepository _repository = new();
    private readonly TenantId _tenant = TenantId.New();

    private GetPendingInstructorInvitationsHandler Handler => new(_repository, new FixedClock(Now));

    private Task AddAsync(TenantId tenant, Guid target, DateTimeOffset issuedAt)
        => _repository.AddAsync(InstructorInvitation.Issue(tenant, target, "+380671234567", "Остап", issuedAt), CancellationToken.None);

    [Fact]
    public async Task ReturnsThePlaceholdersWithAWaitingInvitation()
    {
        var waiting = Guid.NewGuid();
        await AddAsync(_tenant, waiting, Now.AddDays(-1));

        var result = await Handler.HandleAsync(new GetPendingInstructorInvitationsQuery(_tenant), CancellationToken.None);

        Assert.Equal([waiting], result);
    }

    [Fact]
    public async Task SkipsAnExpiredInvitation()
    {
        await AddAsync(_tenant, Guid.NewGuid(), Now - InstructorInvitation.Lifetime - TimeSpan.FromDays(1));

        var result = await Handler.HandleAsync(new GetPendingInstructorInvitationsQuery(_tenant), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task SkipsAnotherTenantsInvitation()
    {
        await AddAsync(TenantId.New(), Guid.NewGuid(), Now);

        var result = await Handler.HandleAsync(new GetPendingInstructorInvitationsQuery(_tenant), CancellationToken.None);

        Assert.Empty(result);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
