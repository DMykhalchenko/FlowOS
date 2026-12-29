// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;

namespace FlowOS.Tests.Component;

// Board Memberships: the group «Закінчуються · N».
public sealed class MembershipsExpiringTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Until = new(2026, 10, 16, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk");

    private static MembershipFeedItem Item(string name, int left, int taken, bool unlimited = false) =>
        new(new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), name, "8 занять", "Active", left, Until.AddDays(-60), Until,
            IsUnlimited: unlimited, IsExpiring: true, ConsumedVisits: taken), name, null, name, "state");

    private static MembershipExpiringRow Row(MembershipFeedItem item) => MembershipExpiringRow.For(item, d => d, Today, "1 заняття", Uk);

    [Fact]
    public void OneVisitLeft_SaysSo_AndADateOtherwise()
    {
        Assert.Equal("1 заняття", Row(Item("Тетяна", left: 1, taken: 7)).When);
        Assert.Equal("до 16 жовт", Row(Item("Леся", left: 2, taken: 6)).When);
        Assert.Equal("до 16 жовт", Row(Item("Безліміт", left: 0, taken: 0, unlimited: true)).When);
    }

    // D52-M4: the warning colour at ≤ 1 visit or ≤ 3 days, quiet otherwise.
    [Fact]
    public void TheWhenIsUrgent_AtOneVisitOrThreeDays_AndQuietOtherwise()
    {
        Assert.True(Row(Item("Тетяна", left: 1, taken: 7)).Urgent);
        Assert.False(Row(Item("Леся", left: 2, taken: 6)).Urgent);
        Assert.True(MembershipExpiringRow.For(Item("Ірина", 5, 3), d => d, new DateOnly(2026, 10, 13), "1", Uk).Urgent);
        Assert.False(MembershipExpiringRow.For(Item("Ірина", 5, 3), d => d, new DateOnly(2026, 10, 12), "1", Uk).Urgent);
    }

    [Fact]
    public void Group_NamesItsSize_AndDrawsTakenAndLeftVisitsAsDots()
    {
        var cut = Render<MembershipsExpiring>(p => p.Add(c => c.Rows, new[] { Row(Item("Тетяна", 1, 7)), Row(Item("Леся", 2, 6)) }));

        Assert.Equal("2", cut.Find(".mexp-count").TextContent);
        Assert.Equal(2, cut.FindAll(".mexp-row").Count);
        var first = cut.FindAll(".mexp-row")[0];
        Assert.Equal(7, first.QuerySelectorAll(".mexp-dot--used").Length);
        Assert.Single(first.QuerySelectorAll(".mexp-dot--left"));
    }

    [Fact]
    public void AnUnlimitedMembership_HasNoDots()
    {
        var cut = Render<MembershipsExpiring>(p => p.Add(c => c.Rows, new[] { Row(Item("Безліміт", 0, 0, unlimited: true)) }));

        Assert.Empty(cut.FindAll(".mexp-dot"));
    }

    [Fact]
    public async Task TappingARow_OpensThatMembership()
    {
        MembershipFeedItem? opened = null;
        var item = Item("Тетяна", 1, 7);
        var cut = Render<MembershipsExpiring>(p => p
            .Add(c => c.Rows, new[] { Row(item) })
            .Add(c => c.OnOpen, (MembershipFeedItem m) => opened = m));

        await cut.Find(".mexp-open").ClickAsync();

        Assert.Same(item, opened);
    }

    // #13784 — the row holds the bare media key; the page asked for it beside its own address and got 404. The initial stands ready for a photo that does not load.
    [Fact]
    public void AFace_IsReadFromTheMediaRoute_AndCarriesTheInitial()
    {
        var item = Item("Тетяна", 1, 7) with { FaceRef = "p.face" };

        var photo = Render<MembershipsExpiring>(p => p.Add(c => c.Rows, new[] { Row(item) })).Find(".mexp-av img");

        Assert.Equal("/media/p.face", photo.GetAttribute("src"));
        Assert.Equal("Т", photo.GetAttribute("data-initials"));
    }
}
