// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #7464 / DEC-270 — who may read the demand of a space, and that the shared threshold is applied by the handler on every group it returns.
public sealed class GetSpaceDemandHandlerTests
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Admin = PlatformActorId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    [Fact]
    public void Threshold_IsThree()
        => Assert.Equal(3, AggregateDisclosure.MinimumGroupSize);

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task SessionRequestGroups_AppearOnlyFromTheThreshold(int people, bool shown)
    {
        var handler = Handler(new SpaceDemandReaderStub(
            [new SessionRequestDemandRow(DayOfWeek.Tuesday, 18, SessionFormat.Group, people)], []));

        var result = await handler.HandleAsync(new GetSpaceDemandQuery(Admin, Space, "Europe/Kyiv"), CancellationToken.None);

        Assert.Equal(shown, result.SessionRequests.Count == 1);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task DisciplineInterest_AppearsOnlyFromTheThreshold(int people, bool shown)
    {
        var handler = Handler(new SpaceDemandReaderStub([], [new DisciplineInterestRow("yoga", people)]));

        var result = await handler.HandleAsync(new GetSpaceDemandQuery(Admin, Space, "Europe/Kyiv"), CancellationToken.None);

        Assert.Equal(shown, result.DisciplineInterest.Count == 1);
    }

    [Fact]
    public async Task ATeacherWhoIsNotAnAdminOfTheSpace_IsRefused()
    {
        var handler = Handler(new SpaceDemandReaderStub([], []));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new GetSpaceDemandQuery(Teacher, Space, "Europe/Kyiv"), CancellationToken.None));

        Assert.Equal("relationships.space_demand_forbidden", ex.Message);
    }

    private static GetSpaceDemandHandler Handler(ISpaceDemandReader reader) => new(new AuthorityStub(), reader);

    private sealed class AuthorityStub : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
            => Task.FromResult(actor == Admin && space == Space);

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>([Admin]);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TenantId>>([Space]);
    }

    private sealed class SpaceDemandReaderStub(
        IReadOnlyList<SessionRequestDemandRow> requests, IReadOnlyList<DisciplineInterestRow> disciplines) : ISpaceDemandReader
    {
        public Task<IReadOnlyList<SessionRequestDemandRow>> GetSessionRequestGroupsAsync(
            TenantId space, string timeZoneId, CancellationToken cancellationToken) => Task.FromResult(requests);

        public Task<IReadOnlyList<DisciplineInterestRow>> GetDisciplineInterestGroupsAsync(
            TenantId space, CancellationToken cancellationToken) => Task.FromResult(disciplines);
    }
}
