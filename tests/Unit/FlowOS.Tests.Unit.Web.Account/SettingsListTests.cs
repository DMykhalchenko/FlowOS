using FlowOS.Web.Components;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #8354, #9134 — the /settings list the boards Settings / DeskSettings draw. The list is a view over the tree, not a second tree: a row only ever opens categories the tree
// already has, and a category with no row is still reachable. Since #9134 the list holds «Акаунт» only: the role groups moved into the «Меню» blocks.
public sealed class SettingsListTests
{
    private static SettingsTreeContext Context(AppFacet facet, bool independent = false, bool hasSpace = false) =>
        new(facet, independent, hasSpace);

    [Fact]
    public void EveryRowCategory_ExistsInTheTree()
    {
        foreach (var row in SettingsList.Every)
            foreach (var id in row.CategoryIds)
                Assert.NotNull(SettingsTree.Find(id));
    }

    [Fact]
    public void EveryRowCategory_BelongsToTheRowsOwnSection()
    {
        foreach (var row in SettingsList.Every)
            foreach (var id in row.CategoryIds)
                Assert.Equal(row.Section, SettingsTree.Find(id)!.Section);
    }

    [Fact]
    public void ACategoryIsInAtMostOneRow()
    {
        var ids = SettingsList.Every.SelectMany(r => r.CategoryIds).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData(AppFacet.Student, false)]
    [InlineData(AppFacet.Teacher, false)]
    [InlineData(AppFacet.Host, true)]
    public void EveryoneSeesTheAccountRows_AndNothingOfTheRoleGroups(AppFacet facet, bool hasSpace)
    {
        var context = new SettingsTreeContext(facet, true, hasSpace, HoldsTeacher: true, HoldsHost: hasSpace);

        var rows = SettingsList.VisibleFor(context);

        Assert.All(rows, r => Assert.Equal(SettingsSection.Account, r.Section));
        Assert.Equal(["profile", SettingsTree.Security, SettingsTree.Privacy, SettingsList.WhatsNew], rows.Select(r => r.Id));
    }

    [Theory]
    [InlineData(SettingsTree.PaymentMethods)]
    [InlineData(SettingsTree.Disciplines)]
    [InlineData(SettingsTree.TeacherBookings)]
    [InlineData(SettingsTree.TeachDisciplines)]
    [InlineData(SettingsTree.SpaceProfile)]
    [InlineData(SettingsTree.Rooms)]
    [InlineData(SettingsTree.Facilitators)]
    public void ARoleCategory_HasNoRow_ButStaysInTheTree(string id)
    {
        var context = new SettingsTreeContext(AppFacet.Host, true, true, HoldsTeacher: true, HoldsHost: true);

        Assert.Null(SettingsList.Find(id, context));
        Assert.Equal(id, SettingsTree.Resolve(id, context));
    }

    // With Release.Shell.MenuBoard off nothing replaces the rows, so the list is the one the boards drew before #9134.
    [Fact]
    public void WithTheMenuBoardOff_TheListKeepsTheRoleRows_AndHasNoSecurityOrPrivacyRow()
    {
        var context = new SettingsTreeContext(AppFacet.Host, true, true, HoldsTeacher: true, HoldsHost: true);

        var rows = SettingsList.VisibleFor(context, menuOwnsRoles: false).Select(r => r.Id).ToList();

        Assert.Contains("payment-methods", rows);
        Assert.Contains("teacher-bookings", rows);
        Assert.Contains("space-profile", rows);
        Assert.DoesNotContain(SettingsTree.Security, rows);
        Assert.DoesNotContain(SettingsTree.Privacy, rows);
    }

    [Fact]
    public void Stack_OpensIntegrationsWithTelegramAndMessenger_AndNothingElseStacks()
    {
        var context = Context(AppFacet.Host, hasSpace: true);

        Assert.Equal([SettingsTree.Integrations, SettingsTree.Telegram, SettingsTree.Messenger], SettingsList.Stack(SettingsTree.Integrations, context));
        Assert.Equal([SettingsTree.Integrations, SettingsTree.Telegram, SettingsTree.Messenger], SettingsList.Stack(SettingsTree.Telegram, context));
        Assert.Equal([SettingsTree.Shop], SettingsList.Stack(SettingsTree.Shop, context));
    }

    [Fact]
    public void Find_ReturnsTheRowOfACategory_AndNullForOneWithoutARow()
    {
        var context = Context(AppFacet.Host, hasSpace: true);

        Assert.Equal(SettingsTree.Security, SettingsList.Find(SettingsTree.Security, context)?.Id);
        Assert.Null(SettingsList.Find(SettingsTree.Notifications, context));
    }

    [Fact]
    public void WhatsNew_IsARouteRow_NotACategory()
    {
        var row = SettingsList.VisibleFor(Context(AppFacet.Student)).Single(r => r.Id == SettingsList.WhatsNew);

        Assert.Equal("/me/whats-new", row.Route);
        Assert.Empty(row.CategoryIds);
    }

    // The ids of the redirect table (docs/ui/redesign/settings-redirect-table.md) that are not categories of their own.
    [Theory]
    [InlineData("leaders", SettingsTree.Facilitators)]
    [InlineData("google", SettingsTree.GoogleCalendar)]
    public void OldIds_AliasToTheCategoryThatCarriesTheirBody(string old, string expected) =>
        Assert.Equal(expected, SettingsDeepLinks.Alias(old, Context(AppFacet.Host, hasSpace: true)));

    [Theory]
    [InlineData("payments", true, SettingsTree.SpacePayments)]
    [InlineData("payments", false, SettingsTree.TeacherPayments)]
    [InlineData("subscription", true, SettingsTree.SpaceSubscription)]
    [InlineData("subscription", false, SettingsTree.TeacherSubscription)]
    public void PaymentsAndSubscription_FollowTheSpaceAPersonHolds(string old, bool hasSpace, string expected)
    {
        var context = new SettingsTreeContext(AppFacet.Host, false, hasSpace, HoldsHost: hasSpace);

        Assert.Equal(expected, SettingsDeepLinks.Alias(old, context));
    }

    [Theory]
    [InlineData("gallery", "/practitioner/profile/edit?active=gallery")]
    [InlineData("practice", "/me/account")]
    [InlineData("shop", null)]
    public void SomeOldIds_LeaveSettingsForARoute(string old, string? route) =>
        Assert.Equal(route, SettingsDeepLinks.RouteFor(old));
}
