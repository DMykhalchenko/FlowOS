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
        Assert.Equal(["profile", SettingsTree.Security, SettingsTree.Privacy, SettingsList.WhatsNew, SettingsList.Feedback], rows.Select(r => r.Id));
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
    public void Stack_FoldsTelegramAndMessengerIntoIntegrations_AndNothingElseStacks()
    {
        var context = Context(AppFacet.Host, hasSpace: true);

        Assert.Equal([SettingsTree.Integrations], SettingsList.Stack(SettingsTree.Integrations, context));
        Assert.Equal([SettingsTree.Integrations], SettingsList.Stack(SettingsTree.Telegram, context));
        Assert.Equal([SettingsTree.Integrations], SettingsList.Stack(SettingsTree.Messenger, context));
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

    [Theory]
    [InlineData(AppFacet.Student, false)]
    [InlineData(AppFacet.Teacher, false)]
    [InlineData(AppFacet.Host, true)]
    public void Feedback_IsTheLastAccountRow_AndALinkToTheFeedbackPage_ForEveryRole(AppFacet facet, bool hasSpace)
    {
        var context = new SettingsTreeContext(facet, true, hasSpace, HoldsTeacher: true, HoldsHost: hasSpace);

        var row = SettingsList.VisibleFor(context).Last();

        Assert.Equal(SettingsList.Feedback, row.Id);
        Assert.Equal("/me/feedback", row.Route);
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

    // #9343 layer 8 — the settings of one place (D52-N9 / D52-N12): the categories of THAT place, level Н of the coverage table.
    [Fact]
    public void ThePlaceRows_OnlyNameCategoriesThatExist_InTheirOwnSection()
    {
        foreach (var place in Enum.GetValues<SettingsPlace>())
            foreach (var row in SettingsList.PlaceRows(place))
                foreach (var id in row.CategoryIds)
                    Assert.Equal(row.Section, SettingsTree.Find(id)!.Section);
    }

    [Fact]
    public void ThePlaceRows_OfASpace_AreItsTwelveCategories_InTheCoverageOrder()
    {
        var rows = SettingsList.VisibleForPlace(SettingsPlace.Space, Context(AppFacet.Host, hasSpace: true));

        Assert.Equal(["space-profile", "space-disciplines", "space-bookings", "membership-plans", "rooms", "facilitators", "shop", "space-payments", "space-integrations", "space-notification-defaults", "space-access", "space-subscription"],
            rows.Select(r => r.Id).ToArray());
    }

    [Fact]
    public void AnAdministrator_IsNotShownThePaymentsAndTheTariff_TheOwnerIs_AndEverythingElseStays()
    {
        var administrator = SettingsList.VisibleForPlace(SettingsPlace.Space, new SettingsTreeContext(AppFacet.Host, HasSpace: true, HoldsHost: true, IsSpaceOwner: false)).Select(r => r.Id).ToArray();
        var owner = SettingsList.VisibleForPlace(SettingsPlace.Space, new SettingsTreeContext(AppFacet.Host, HasSpace: true, HoldsHost: true, IsSpaceOwner: true)).Select(r => r.Id).ToArray();

        Assert.DoesNotContain("space-payments", administrator);
        Assert.DoesNotContain("space-subscription", administrator);
        Assert.Contains("space-access", administrator);
        Assert.Equal(owner.Where(id => id is not ("space-payments" or "space-subscription")), administrator);
        Assert.Contains("space-payments", owner);
        Assert.Contains("space-subscription", owner);
    }

    [Fact]
    public void ADeepLinkToTheTariffOrThePayments_IsNotAVisibleCategory_ForAnAdministrator()
    {
        var administrator = new SettingsTreeContext(AppFacet.Host, HasSpace: true, HoldsHost: true, IsSpaceOwner: false);

        Assert.False(SettingsTree.IsVisibleRequest(SettingsTree.SpacePayments, administrator));
        Assert.False(SettingsTree.IsVisibleRequest(SettingsTree.SpaceSubscription, administrator));
        Assert.True(SettingsTree.IsVisibleRequest(SettingsTree.SpaceAccess, administrator));
    }

    [Fact]
    public void ThePlaceRows_OfATeacherWithNoSpace_HoldTheirIndependentCategories_AndASpaceOwnerOnlyTheSharedOnes()
    {
        var alone = SettingsList.VisibleForPlace(SettingsPlace.Teach, new SettingsTreeContext(AppFacet.Teacher, IsIndependentTeacher: true, HoldsTeacher: true)).Select(r => r.Id).ToArray();
        var withSpace = SettingsList.VisibleForPlace(SettingsPlace.Teach, new SettingsTreeContext(AppFacet.Host, IsIndependentTeacher: false, HasSpace: true, HoldsTeacher: true, HoldsHost: true)).Select(r => r.Id).ToArray();

        Assert.Equal(["teach-disciplines", "teacher-bookings", "teacher-people", "teacher-payments", "google-calendar", "public-feed", "teacher-notifications", "teacher-subscription"], alone);
        Assert.Equal(["teach-disciplines", "teacher-bookings", "teacher-people", "google-calendar", "teacher-notifications"], withSpace);   // payouts, public feed and a plan are an independent teacher's
    }

    [Fact]
    public void ThePlaceRows_OfLearning_AreDisciplinesAndTheFavourites_TheLatterAnOpenRouteToTheFeedCell()
    {
        Assert.Equal(["disciplines", "favourites"], SettingsList.VisibleForPlace(SettingsPlace.Learn, Context(AppFacet.Student)).Select(r => r.Id).ToArray());
        Assert.Equal("/me/feed?group=favorites", SettingsList.PlaceRows(SettingsPlace.Learn).Single(r => r.Id == "favourites").Route);
    }

    [Fact]
    public void ThePlaceRows_ASpaceTheCallerDoesNotHold_AreEmpty()
    {
        Assert.Empty(SettingsList.VisibleForPlace(SettingsPlace.Space, Context(AppFacet.Student)));
    }

    [Theory]
    [InlineData("space", SettingsPlace.Space)]
    [InlineData("TEACH", SettingsPlace.Teach)]
    [InlineData(" learn ", SettingsPlace.Learn)]
    public void APlace_IsParsedFromTheQuery(string value, SettingsPlace expected) => Assert.Equal(expected, SettingsPlaces.Parse(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("studio")]
    public void AnUnknownPlace_IsNoPlace(string? value) => Assert.Null(SettingsPlaces.Parse(value));

    [Fact]
    public void ThePlaceHref_RoundTripsThroughTheParser()
    {
        foreach (var place in Enum.GetValues<SettingsPlace>())
            Assert.Equal($"/settings?place={SettingsPlaces.Slug(place)}", SettingsPlaces.Href(place));
    }
}
