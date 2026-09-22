// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class GetSubscriptionStatusCountsQueryHandlerTests
{
    [Fact]
    public async Task ReturnsWhateverTheRepositoryCounts()
    {
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        var counts = new Dictionary<SubscriptionStatus, int> { [SubscriptionStatus.Active] = 9 };
        subscriptions.CountByStatusAsync(default).ReturnsForAnyArgs(counts);

        var result = await new GetSubscriptionStatusCountsQueryHandler(subscriptions)
            .HandleAsync(new GetSubscriptionStatusCountsQuery(), CancellationToken.None);

        Assert.Same(counts, result);
        await subscriptions.Received(1).CountByStatusAsync(Arg.Any<CancellationToken>());
    }
}
