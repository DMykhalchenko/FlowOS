// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6264 — the workspace grid has no centre and no swipe, so it takes the facet's rank order directly
// instead of the ring's centre-out fan-out (FeedGroupOrderTests pins the ring, which is unchanged).
// Sections stay contiguous and keep the ring's SectionIds; only the ORDER of units differs.
public sealed class WorkspaceGridOrderTests
{
    private static readonly string[] Student = [FlowOSRoles.Student];
    private static readonly string[] Teacher = [FlowOSRoles.Student, FlowOSRoles.Teacher];
    private static readonly string[] Host = [FlowOSRoles.Student, FlowOSRoles.Host];

    private static IReadOnlyList<FeedGroupPlacement> Grid(string[] roles) =>
        FeedGroupPolicy.ArrangeForGrid([.. FeedGroupPolicy.Resolve(roles).Select(g => g.Id)], roles);

    private static string[] Units(IReadOnlyList<FeedGroupPlacement> grid)
    {
        var units = new List<string>();
        foreach (var p in grid)
        {
            var key = p.SectionId ?? p.Id;
            if (units.Count == 0 || units[^1] != key)
                units.Add(key);
        }

        return [.. units];
    }

    [Fact]
    public void Student_Grid_IsTheRankList()
    {
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.DiscoverId],
            Grid(Student).Select(p => p.Id));
    }

    [Fact]
    public void Host_Grid_Units_AreInRankOrder()
    {
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.SectionMoney, FeedGroupPolicy.SectionPeople, FeedGroupPolicy.SectionClasses, FeedGroupPolicy.SectionCommunity],
            Units(Grid(Host)));
    }

    [Fact]
    public void Teacher_Grid_Units_AreInRankOrder()
    {
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.SectionClasses, FeedGroupPolicy.SectionPeople, FeedGroupPolicy.SectionMoney, FeedGroupPolicy.SectionCommunity],
            Units(Grid(Teacher)));
    }

    [Theory]
    [MemberData(nameof(Facets))]
    public void Grid_KeepsTheRingsCellsAndSections(string[] roles)
    {
        var ring = FeedGroupPolicy.Resolve(roles).ToDictionary(g => g.Id, g => g.SectionId);
        var grid = Grid(roles);

        Assert.Equal(ring.Count, grid.Count);
        Assert.All(grid, p => Assert.Equal(ring[p.Id], p.SectionId));
        var units = Units(grid);
        Assert.Equal(units.Length, units.Distinct().Count());
    }

    public static TheoryData<string[]> Facets() => new() { Student, Teacher, Host };
}
