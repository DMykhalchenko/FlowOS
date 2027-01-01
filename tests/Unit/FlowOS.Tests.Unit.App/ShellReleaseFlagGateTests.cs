// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellReleaseFlagGateTests
{
    // #13954 — what is finished for the phone is named in the gate; everything else stays out of the app.
    [Fact]
    public void OnlyTheDockOfThePhoneAndTheHelpMark_AreOn_AndEveryOtherDeclaredFlagReadsOff()
    {
        var gate = new ShellReleaseFlagGate();

        Assert.Equal([ReleaseFlags.HelpChoice, ReleaseFlags.ShellDockPrimaryAction], ReleaseFlags.All.Where(gate.IsEnabled));
    }
}
