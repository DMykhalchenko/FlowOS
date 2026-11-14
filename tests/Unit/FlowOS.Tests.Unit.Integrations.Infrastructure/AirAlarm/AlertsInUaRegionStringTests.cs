// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.AirAlarm;

// The characters are those documented at devs.alerts.in.ua on 2026-11-14 (air-alarm-source-blueprint.md → what the providers' pages say). The
// shape is NOT yet measured on a real response — no token exists — so the bare and the quoted forms are both held until one is recorded.
public sealed class AlertsInUaRegionStringTests
{
    [Fact]
    public void EachCharacterIsTheLevelOfTheUidAtItsPosition()
    {
        var levels = AlertsInUaRegionString.Parse("NRYNP")!;

        Assert.Equal(AlarmLevel.None, levels["0"]);
        Assert.Equal(AlarmLevel.Red, levels["1"]);
        Assert.Equal(AlarmLevel.Yellow, levels["2"]);
        Assert.Equal(AlarmLevel.None, levels["3"]);
        Assert.Equal(AlarmLevel.Partial, levels["4"]); // P: something INSIDE the unit — a yellow line for it, never an alarm
        Assert.Equal(5, levels.Count);
    }

    [Fact]
    public void ASpaceIsAUidWithNoUnit_AndIsLeftOut_NotReadAsQuiet()
    {
        var levels = AlertsInUaRegionString.Parse("N  R")!;

        Assert.Equal(["0", "3"], levels.Keys.Order());
        Assert.Equal(AlarmLevel.Red, levels["3"]);
    }

    [Theory]
    [InlineData("\"NRN\"")]
    [InlineData("NRN")]
    [InlineData("NRN\n")]
    [InlineData("\"NRN\"\r\n")]
    public void TheBodyIsAcceptedBare_QuotedAsJson_WithATrailingNewline(string body)
    {
        var levels = AlertsInUaRegionString.Parse(body)!;

        Assert.Equal(3, levels.Count);
        Assert.Equal(AlarmLevel.Red, levels["1"]);
    }

    [Fact]
    public void ATrailingSpaceInsideTheString_IsNotTrimmedAway()
    {
        // Positions are UIDs: trimming a bare body's spaces would be harmless at the end, but a leading space shifts every UID.
        var levels = AlertsInUaRegionString.Parse(" RN")!;

        Assert.Equal(["1", "2"], levels.Keys.Order());
        Assert.Equal(AlarmLevel.Red, levels["1"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    [InlineData("NRXN")]            // a character FlowOS does not know
    [InlineData("NANN")]            // the v1 letter: red and yellow collapsed, not this endpoint
    [InlineData("nrn")]
    [InlineData("{\"message\":\"x\"}")]
    [InlineData("<html>")]
    [InlineData("\"NR")]            // a quote that never closes
    public void ABodyItDoesNotUnderstand_GivesNoState(string body)
    {
        Assert.Null(AlertsInUaRegionString.Parse(body));
    }
}
