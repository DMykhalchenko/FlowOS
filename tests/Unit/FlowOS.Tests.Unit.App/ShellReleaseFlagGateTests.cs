// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellReleaseFlagGateTests
{
    [Fact]
    public void EveryDeclaredFlag_ReadsOff()
    {
        var gate = new ShellReleaseFlagGate();

        Assert.NotEmpty(ReleaseFlags.All);
        Assert.All(ReleaseFlags.All, flag => Assert.False(gate.IsEnabled(flag), flag.ConfigKey));
    }
}
