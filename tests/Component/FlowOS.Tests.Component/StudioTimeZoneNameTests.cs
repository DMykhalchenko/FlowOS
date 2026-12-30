// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #13817 — found on a phone with Android 10: its time zone data has «Europe/Kiev» and no «Europe/Kyiv», and the app's first screen fell over before it drew anything.
public sealed class StudioTimeZoneNameTests
{
    private static Func<string, TimeZoneInfo> DeviceThatKnows(params string[] names) => id =>
        names.Contains(id) ? TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(2), id, id) : throw new TimeZoneNotFoundException(id);

    [Fact]
    public void AnOldDevice_KnowsKyivByItsFormerName() =>
        Assert.Equal("Europe/Kiev", StudioTime.Resolve("Europe/Kyiv", DeviceThatKnows("Europe/Kiev")).Id);

    [Fact]
    public void ANewDevice_UsesTheNameAsked() =>
        Assert.Equal("Europe/Kyiv", StudioTime.Resolve("Europe/Kyiv", DeviceThatKnows("Europe/Kyiv", "Europe/Kiev")).Id);

    [Theory]
    [InlineData("Europe/Kyiv")]
    [InlineData("Europe/Kiev")]
    public void AMistypedZone_FallsBackToKyiv_UnderEitherName(string known) =>
        Assert.Equal(known, StudioTime.Resolve("Europe/Kyyiv", DeviceThatKnows(known)).Id);
}
