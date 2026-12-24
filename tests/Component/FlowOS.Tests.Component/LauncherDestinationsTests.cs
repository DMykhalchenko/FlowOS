// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// D52-K17: «Меню» is lit on every page a launcher-sheet tile opens, the student's «Навчання» tiles included (#13428).
public sealed class LauncherDestinationsTests
{
    [Theory]
    [InlineData("me/teachers")]
    [InlineData("me/memberships")]
    [InlineData("me/payments")]
    [InlineData("me/plans")]
    [InlineData("me/requests")]
    [InlineData("me/settings/disciplines")]
    [InlineData("me/payments?item=1")]
    [InlineData("me/plans/abc")]
    [InlineData("practitioner/find-hall")]
    [InlineData("admin/payments")]
    [InlineData("me/feed?group=favorites")]
    public void ATilePage_LightsTheMenu(string path) => Assert.True(LauncherDestinations.IsLauncherDestination(path));

    [Theory]
    [InlineData("me/feed")]
    [InlineData("me/feed?group=actual")]
    [InlineData("calendar")]
    [InlineData("me/messages")]
    [InlineData("me/notifications")]
    [InlineData("me/teachers-nearby")]
    [InlineData("me/settings")]
    public void OtherPages_DoNot(string path) => Assert.False(LauncherDestinations.IsLauncherDestination(path));
}
