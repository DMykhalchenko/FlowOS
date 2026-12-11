// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application;

public sealed class StudioIntegrationsForOperatorTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-6027");

    [Fact]
    public async Task Handle_ReadsTheRequestedStudio_AndReturnsWhatTheRepositoryHolds()
    {
        var studio = Guid.NewGuid();
        var row = new StudioIntegration(ExternalProvider.Google, ExternalCapability.CalendarSync, true, DateTimeOffset.UtcNow, null);
        var repository = new FakeRepository([row]);

        var result = await new ListStudioIntegrationsForOperatorHandler(repository)
            .HandleAsync(new ListStudioIntegrationsForOperatorQuery(Operator, studio), CancellationToken.None);

        Assert.Equal(studio, repository.LastStudio);
        Assert.Same(row, Assert.Single(result));
    }

    [Fact]
    public async Task Handle_WhenTheReadFails_Throws_SoTheSectionCannotReadAsEmptyOrHealthy()
    {
        var repository = new FakeRepository([]) { Fail = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ListStudioIntegrationsForOperatorHandler(repository)
                .HandleAsync(new ListStudioIntegrationsForOperatorQuery(Operator, Guid.NewGuid()), CancellationToken.None));
    }

    // State only: the shape the operator receives has nowhere to put a token, an account reference or an error text.
    [Fact]
    public void TheOperatorView_CarriesStateOnly_NeverACredentialOrAnErrorText()
    {
        var properties = typeof(StudioIntegration).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(
            ["Capability", "ConnectedAtUtc", "IsConnected", "LastFailureAtUtc", "Provider"],
            properties);
    }

    private sealed class FakeRepository(IReadOnlyList<StudioIntegration> rows) : IPlatformAdminIntegrationRepository
    {
        public Guid LastStudio { get; private set; }

        public bool Fail { get; init; }

        public Task<IReadOnlyList<StudioIntegration>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken)
        {
            LastStudio = studioId;
            return Fail ? throw new InvalidOperationException("read failed") : Task.FromResult(rows);
        }

        public Task<IReadOnlyList<IntegrationFailureGroup>> ListFailureGroupsAsync(
            DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
            => throw new NotSupportedException("not exercised by this test");

        public Task<FlowOS.BuildingBlocks.Application.Platform.ProviderActivity> GetProviderActivityAsync(
            FlowOS.Modules.Integrations.Domain.Enums.ExternalProvider provider, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken)
            => throw new NotSupportedException("not exercised by this test");
    }
}
