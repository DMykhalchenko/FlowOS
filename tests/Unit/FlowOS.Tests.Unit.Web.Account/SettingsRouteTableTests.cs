// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class SettingsRouteTableTests
{
    [Theory]
    [InlineData("/practitioner/instructors", "/settings?place=space")]
    [InlineData("/practitioner/instructors/", "/settings?place=space")]
    [InlineData("/practitioner/instructors?invite=1", "/settings?place=space")]
    [InlineData("/Practitioner/Instructors/new", "/settings?place=space")]
    [InlineData("/admin/practitioners", "/settings?place=space")]
    [InlineData("/admin/settings/billing/plans", "/settings?place=space")]
    [InlineData("/practitioner/profile", "/settings?place=teach")]
    [InlineData("/me/whats-new", "/settings")]
    public void ParentFor_LeadsToTheTreeOfThePage(string path, string parent) =>
        Assert.Equal(parent, SettingsRouteTable.ParentFor(path));

    [Theory]
    [InlineData("/settings")]
    [InlineData("/practitioner/instructors-archive")]
    [InlineData("")]
    [InlineData(null)]
    public void ParentFor_IsNullOutsideTheTable(string? path) =>
        Assert.Null(SettingsRouteTable.ParentFor(path));

    [Fact]
    public void EveryRowOfTheTable_HasAParent_ThatIsAnInTreeAddress()
    {
        Assert.NotEmpty(SettingsRouteTable.Rows);
        foreach (var (route, place) in SettingsRouteTable.Rows)
        {
            var parent = SettingsRouteTable.ParentFor(route);
            Assert.Equal(SettingsRouteTable.Parent(place), parent);
            Assert.StartsWith("/settings", parent);
        }
    }
}
