// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#5988 — a thin pass-through that wraps the repository's count into the summary type; pins the
/// window it forwards.</summary>
public sealed class GetSmsSpendForOperatorHandlerTests
{
    [Fact]
    public async Task WrapsTheRepositoryCountIntoTheSummary()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        var from = DateTimeOffset.UtcNow.AddDays(-30);
        var to = DateTimeOffset.UtcNow;
        sms.CountIssuedAsync(from, to, default).ReturnsForAnyArgs(842);

        var result = await new GetSmsSpendForOperatorHandler(sms)
            .HandleAsync(new GetSmsSpendForOperatorQuery(from, to), CancellationToken.None);

        Assert.Equal(842, result.IssuedCount);
        await sms.Received(1).CountIssuedAsync(from, to, Arg.Any<CancellationToken>());
    }
}
