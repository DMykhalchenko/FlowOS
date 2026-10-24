using FlowOS.Web.Components;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #8354 — the /settings list the boards Settings / DeskSettings draw. The list is a view over the tree, not a second
// tree: a row only ever opens categories the tree already has, and a category with no row is still reachable.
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

    [Fact]
    public void Student_SeesAccountAndStudentRows_Only()
    {
        var rows = SettingsList.VisibleFor(Context(AppFacet.Student));

        Assert.All(rows, r => Assert.True(r.Section is SettingsSection.Account or SettingsSection.Student));
        Assert.Contains(rows, r => r.Id == "profile");
        Assert.Contains(rows, r => r.Id == "payment-methods");
    }

    [Fact]
    public void Host_WithoutASpace_HasNoSpaceRows()
    {
        Assert.DoesNotContain(SettingsList.VisibleFor(Context(AppFacet.Host)), r => r.Section == SettingsSection.Space);
        Assert.Contains(SettingsList.VisibleFor(Context(AppFacet.Host, hasSpace: true)), r => r.Section == SettingsSection.Space);
    }

    [Fact]
    public void TeacherWhoAlsoHosts_GetsTheTeacherAndSpaceRows_OnTheTeacherFacet()
    {
        var rows = SettingsList.VisibleFor(new SettingsTreeContext(AppFacet.Teacher, HasSpace: true, HoldsTeacher: true, HoldsHost: true));

        Assert.Contains(rows, r => r.Section == SettingsSection.Teacher);
        Assert.Contains(rows, r => r.Section == SettingsSection.Space);
    }

    [Fact]
    public void StudioEmployedTeacher_HasNoPayoutsOrPlanRow_AndTheIndependentOneHasBoth()
    {
        var employed = SettingsList.VisibleFor(Context(AppFacet.Teacher)).Select(r => r.Id).ToList();
        var independent = SettingsList.VisibleFor(Context(AppFacet.Teacher, independent: true)).Select(r => r.Id).ToList();

        Assert.DoesNotContain("teacher-payments", employed);
        Assert.DoesNotContain("teacher-subscription", employed);
        Assert.Contains("teacher-payments", independent);
        Assert.Contains("teacher-subscription", independent);
    }

    [Fact]
    public void MergedRow_OpensItsFirstVisibleCategory_AndStacksTheVisibleOnes()
    {
        var employed = SettingsList.VisibleFor(Context(AppFacet.Teacher)).Single(r => r.Id == "teacher-integrations");
        var independent = SettingsList.VisibleFor(Context(AppFacet.Teacher, independent: true)).Single(r => r.Id == "teacher-integrations");

        Assert.Equal([SettingsTree.GoogleCalendar], SettingsList.VisibleCategories(employed, Context(AppFacet.Teacher)));
        Assert.Equal(
            [SettingsTree.GoogleCalendar, SettingsTree.PublicFeed],
            SettingsList.VisibleCategories(independent, Context(AppFacet.Teacher, independent: true)));
    }

    [Fact]
    public void Find_ReturnsTheRowOfACategory_AndNullForOneWithoutARow()
    {
        var context = Context(AppFacet.Host, hasSpace: true);

        Assert.Equal("space-integrations", SettingsList.Find(SettingsTree.Telegram, context)?.Id);
        Assert.Null(SettingsList.Find(SettingsTree.Notifications, context));
    }

    [Fact]
    public void WhatsNew_IsARouteRow_NotACategory()
    {
        var row = SettingsList.VisibleFor(Context(AppFacet.Student)).Single(r => r.Id == SettingsList.WhatsNew);

        Assert.Equal("/me/whats-new", row.Route);
        Assert.Empty(row.CategoryIds);
    }
}
