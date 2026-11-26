// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using FlowOS.Modules.Telegram.Application.Ports;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class CountTelegramSignInCodesHandlerTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ForwardsTheWindowAndReturnsTheCount()
    {
        var codes = Substitute.For<ITelegramSignInCodeRepository>();
        codes.CountIssuedAsync(Anchor.AddDays(-7), Anchor, default).ReturnsForAnyArgs(640);

        var count = await new CountTelegramSignInCodesHandler(codes)
            .HandleAsync(new CountTelegramSignInCodesQuery(Anchor.AddDays(-7), Anchor), CancellationToken.None);

        Assert.Equal(640, count);
        await codes.Received(1).CountIssuedAsync(Anchor.AddDays(-7), Anchor, Arg.Any<CancellationToken>());
    }
}
