// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Component;

// #10630 / D52-P11, D52-P11b (board ProfileChecklistStudent): the count, the six items — a done one is a check, an open one a ring and a key to the place that fixes it,
// the optional favourites a dashed ring and «optional» — and «Більше не нагадувати» only when the caller can hide the reminder.
public sealed class ProfileChecklistSheetTests : FlowOSTestContext
{
    private static StudentProfileChecklist Checklist(bool followsAnyone = false) =>
        StudentProfileChecklist.For(new(HasPhoto: true, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: null, Interests: 0, FollowsAnyone: followsAnyone));

    [Fact]
    public void ListsTheItems_WithTheCountOfTheRequiredOnes_AndAKeyOnlyOnTheOpenOnes()
    {
        var cut = Render<ProfileChecklistSheet>(p => p.Add(x => x.Checklist, Checklist()).Add(x => x.OnClose, () => { }));

        Assert.Equal("3 of 5 done", cut.Find("[data-testid=profile-checklist-progress]").TextContent.Trim());
        Assert.Equal(["Photo", "FullName", "Phone", "Email", "Interests", "Favourites"], cut.FindAll(".pcs-item").Select(li => li.GetAttribute("data-item")!).ToArray());
        Assert.Equal(3, cut.FindAll(".pcs-mark--done").Count);
        Assert.Equal(2, cut.FindAll(".pcs-mark--open").Count);
        Assert.Equal("/settings?active=security", cut.Find("[data-item=Email] .pcs-fix").GetAttribute("href"));
        Assert.Equal("/settings?active=disciplines", cut.Find("[data-item=Interests] .pcs-fix").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-item=Photo] .pcs-fix"));
    }

    [Fact]
    public void Favourites_IsADashedOptionalItem_ThatLeadsToTheCatalogue_AndADoneOneHasNoKey()
    {
        var open = Render<ProfileChecklistSheet>(p => p.Add(x => x.Checklist, Checklist(followsAnyone: false)).Add(x => x.OnClose, () => { }));
        var done = Render<ProfileChecklistSheet>(p => p.Add(x => x.Checklist, Checklist(followsAnyone: true)).Add(x => x.OnClose, () => { }));

        Assert.NotNull(open.Find("[data-item=Favourites] .pcs-mark--optional"));
        Assert.Equal("optional", open.Find("[data-item=Favourites] .pcs-sub").TextContent.Trim());
        Assert.Equal("/practitioners", open.Find("[data-item=Favourites] .pcs-fix").GetAttribute("href"));
        Assert.Equal("3 of 5 done", done.Find("[data-testid=profile-checklist-progress]").TextContent.Trim());   // never counted
        Assert.NotNull(done.Find("[data-item=Favourites] .pcs-mark--done"));
        Assert.Empty(done.FindAll("[data-item=Favourites] .pcs-fix"));
    }

    [Fact]
    public void HideReminder_IsDrawnOnlyWithACallback_AndRaisesIt()
    {
        var hidden = 0;
        var without = Render<ProfileChecklistSheet>(p => p.Add(x => x.Checklist, Checklist()).Add(x => x.OnClose, () => { }));
        var with = Render<ProfileChecklistSheet>(p => p.Add(x => x.Checklist, Checklist()).Add(x => x.OnClose, () => { })
            .Add(x => x.OnHideReminder, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => hidden++)));

        Assert.Empty(without.FindAll("[data-testid=profile-checklist-hide]"));
        with.Find("[data-testid=profile-checklist-hide]").Click();
        Assert.Equal(1, hidden);
    }
}
