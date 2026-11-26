// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Tenants;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#5990 — a thin pass-through, but the one thing worth pinning: it calls the repository's counting
/// method, not the paged listing one (which would fetch and discard rows for no reason).</summary>
public sealed class GetStudioStatusCountsQueryHandlerTests
{
    [Fact]
    public async Task ReturnsWhateverTheRepositoryCounts()
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        var counts = new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 4, [TenantStatus.Deactivated] = 1 };
        studios.CountByStatusAsync(default).ReturnsForAnyArgs(counts);

        var result = await new GetStudioStatusCountsQueryHandler(studios)
            .HandleAsync(new GetStudioStatusCountsQuery(), CancellationToken.None);

        Assert.Same(counts, result);
        await studios.Received(1).CountByStatusAsync(Arg.Any<CancellationToken>());
        await studios.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, default, default, default);
    }
}
