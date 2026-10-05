// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Releases;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure;

public class ReleaseFlagGateTests
{
    private static readonly ReleaseFlag SampleFlag = new(
        name: "Release.Sample.Behaviour",
        owner: "platform",
        removalDeadline: new DateOnly(2099, 1, 1),
        purpose: "fixture for the gate's on/off states");

    private static ReleaseFlagGate GateWith(params (string key, string? value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.key, s.value)))
            .Build();
        return new ReleaseFlagGate(configuration);
    }

    [Fact]
    public void IsEnabled_IsFalse_WhenFlagAbsentFromConfig()
    {
        var gate = GateWith();

        Assert.False(gate.IsEnabled(SampleFlag));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    [InlineData("TRUE")]
    [InlineData("  true  ")]
    public void IsEnabled_IsTrue_WhenConfigValueParsesAsBooleanTrue(string value)
    {
        var gate = GateWith(("Release:Sample:Behaviour", value));

        Assert.True(gate.IsEnabled(SampleFlag));
    }

    [Fact]
    public void IsEnabled_IsFalse_WhenConfigKeyIsOff()
    {
        var gate = GateWith(("Release:Sample:Behaviour", "false"));

        Assert.False(gate.IsEnabled(SampleFlag));
    }

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData("on")]
    public void IsEnabled_IsFalse_WhenConfigValueIsNotABoolean(string value)
    {
        var gate = GateWith(("Release:Sample:Behaviour", value));

        Assert.False(gate.IsEnabled(SampleFlag));
    }
}
