using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// The «Меню» tiles draw FlowIcon glyphs (D33-I4, #7549). The class of gap this file exists for is unchanged since #6106: a new or renamed
// tile id with no glyph used to fall back to a dot, silently. Now a tile id with no FlowIcon name — or a name FlowIcon does not draw — is red.
public sealed class WorkspaceTileIconsTests : FlowOSTestContext
{
    [Fact]
    public void EveryTileId_HasAName()
    {
        string[] expected =
        [
            FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ScheduleId, FeedGroupPolicy.StudioId,
            FeedGroupPolicy.PaymentsId, FeedGroupPolicy.ClientsId, FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.BookingsId,
            FeedGroupPolicy.OrdersId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.PractitionersId,
            FeedGroupPolicy.HostLeasesId, FeedGroupPolicy.StudioRelationsId,
            LauncherAccountTiles.FindHallId, LauncherAccountTiles.ProfileId, LauncherAccountTiles.FeedbackId,
        ];

        Assert.Equal(expected.Order(), WorkspaceTileIcons.TileIds.Order());
        Assert.All(expected, id => Assert.False(string.IsNullOrWhiteSpace(WorkspaceTileIcons.NameFor(id)), id));
    }

    [Fact]
    public void EveryName_IsADrawnFlowIconGlyph_NotAnEmptySvg()
    {
        foreach (var id in WorkspaceTileIcons.TileIds)
        {
            var name = WorkspaceTileIcons.NameFor(id)!;
            var cut = Render<FlowIcon>(parameters => parameters.Add(p => p.Name, name).Add(p => p.Decorative, true));

            Assert.True(
                cut.FindAll("svg path, svg circle, svg rect, svg line, svg polyline, svg g").Count > 0,
                $"tile «{id}» names FlowIcon glyph «{name}», which draws nothing");
        }
    }

    [Fact]
    public void AnUnknownTileId_HasNoName()
    {
        Assert.Null(WorkspaceTileIcons.NameFor("not-a-tile"));
    }
}
