// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application;

/// <summary>#5989 — a thin pass-through: pins the window it forwards, not the repository's own grouping.</summary>
public sealed class ListIntegrationFailuresForOperatorHandlerTests
{
    [Fact]
    public async Task ReturnsWhateverTheRepositoryGroups()
    {
        var integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
        var from = DateTimeOffset.UtcNow.AddDays(-30);
        var to = DateTimeOffset.UtcNow;
        var groups = new List<IntegrationFailureGroup>
        {
            new(Guid.NewGuid(), ExternalProvider.Google, "token_refresh_failed", 3, to),
        };
        integrations.ListFailureGroupsAsync(from, to, default).ReturnsForAnyArgs(groups);

        var result = await new ListIntegrationFailuresForOperatorHandler(integrations)
            .HandleAsync(new ListIntegrationFailuresForOperatorQuery(from, to), CancellationToken.None);

        Assert.Same(groups, result);
        await integrations.Received(1).ListFailureGroupsAsync(from, to, Arg.Any<CancellationToken>());
    }
}
