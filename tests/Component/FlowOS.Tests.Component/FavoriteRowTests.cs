// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// A followed person or space of «Обране»: the face or the logo they already have, the initials only without one (#9143).
public sealed class FavoriteRowTests : FlowOSTestContext
{
    [Fact]
    public void AMediaRef_IsDrawnAsThePhoto_NotAsInitials()
    {
        var cut = Render<FavoriteRow>(p => p.Add(c => c.Name, "Олена Коваль").Add(c => c.Next, "—").Add(c => c.MediaRef, "face-ref"));

        Assert.Equal("/media/face-ref", cut.Find(".fav-disc img").GetAttribute("src"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyASpace_HasTheGroundOfALogo(bool space)
    {
        var cut = Render<FavoriteRow>(p => p.Add(c => c.Name, "Простір").Add(c => c.Next, "—").Add(c => c.MediaRef, "ref").Add(c => c.Space, space));

        Assert.Equal(space, cut.Find(".fav-disc img").ClassList.Contains("space-logo"));
    }

    [Fact]
    public void NoMediaRef_KeepsTheInitials()
    {
        var cut = Render<FavoriteRow>(p => p.Add(c => c.Name, "Олена Коваль").Add(c => c.Next, "—"));

        Assert.Empty(cut.FindAll(".fav-disc img"));
        Assert.Equal("ОК", cut.Find(".fav-disc").TextContent.Trim());
    }
}
