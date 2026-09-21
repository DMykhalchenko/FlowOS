// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

public sealed class StudioPaymentConnectionsForOperatorTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-6026");

    [Fact]
    public async Task Handle_ReadsTheRequestedStudio_AndReturnsWhatTheRepositoryHolds()
    {
        var studio = Guid.NewGuid();
        var row = new StudioPaymentConnection(
            PaymentProvider.Monobank, PaymentProviderConnectionStatus.Connected, DateTimeOffset.UtcNow, null, null);
        var repository = new FakeRepository([row]);

        var result = await new GetStudioPaymentConnectionsForOperatorHandler(repository)
            .HandleAsync(new GetStudioPaymentConnectionsForOperatorQuery(Operator, studio), CancellationToken.None);

        Assert.Equal(studio, repository.LastStudio);
        Assert.Same(row, Assert.Single(result));
    }

    [Fact]
    public async Task Handle_WhenTheReadFails_Throws_SoTheSectionCannotReadAsEmptyOrHealthy()
    {
        var repository = new FakeRepository([]) { Fail = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GetStudioPaymentConnectionsForOperatorHandler(repository)
                .HandleAsync(new GetStudioPaymentConnectionsForOperatorQuery(Operator, Guid.NewGuid()), CancellationToken.None));
    }

    // State only: the shape the operator receives has nowhere to put a secret, so no future edit can leak one
    // without changing this list on purpose.
    [Fact]
    public void TheOperatorView_CarriesStateOnly_NeverACredentialOrPayoutDestination()
    {
        var properties = typeof(StudioPaymentConnection).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(
            ["ConnectedAtUtc", "DisconnectedAtUtc", "LastVerifiedAtUtc", "Provider", "Status"],
            properties);
    }

    private sealed class FakeRepository(IReadOnlyList<StudioPaymentConnection> rows) : IPlatformAdminPaymentConnectionRepository
    {
        public Guid LastStudio { get; private set; }

        public bool Fail { get; init; }

        public Task<IReadOnlyList<StudioPaymentConnection>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken)
        {
            LastStudio = studioId;
            return Fail ? throw new InvalidOperationException("read failed") : Task.FromResult(rows);
        }
    }
}
