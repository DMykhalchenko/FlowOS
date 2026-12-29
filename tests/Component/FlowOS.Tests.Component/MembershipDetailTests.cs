using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Component;

// #6726 — MembershipDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md): the membership's
// state is the badge row, not the hero's context line; «Діє до» and the visits left are labelled facts.
public sealed class MembershipDetailTests : FlowOSTestContext
{
    public MembershipDetailTests()
    {
        Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>());
    }

    private IRenderedComponent<MembershipDetail> RenderDetail(string status, int remaining, bool unlimited = false)
    {
        return Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", status, remaining,
                DateTimeOffset.UtcNow.AddDays(-20), DateTimeOffset.UtcNow.AddDays(10), IsUnlimited: unlimited))
            .Add(c => c.TenantId, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Active", "ok")]
    [InlineData("Suspended", "wait")]
    [InlineData("Expired", "term")]
    public void Status_IsADotAndAWord_ToneFollowingTheState(string status, string tone)
    {
        var cut = RenderDetail(status, remaining: 3);

        var state = Assert.Single(cut.FindAll(".mbd-state"));
        Assert.Contains($"mbd-state--{tone}", state.ClassList);
        Assert.Single(state.QuerySelectorAll(".mbd-state-dot"));
        Assert.Empty(cut.FindAll(".mbd-badge"));
        Assert.Empty(cut.FindAll(".mbd-hero-ctx"));
    }

    [Fact]
    public void AnUnknownStatus_DrawsNoBadge_NotTheEnumName()
    {
        var cut = RenderDetail("Frozen", remaining: 3);

        Assert.Empty(cut.FindAll(".mbd-state"));
        Assert.DoesNotContain("Frozen", cut.Markup);
    }

    // #8655 — nothing stores an Expired status: a membership past its term is Active in the store, so the sheet
    // reads the term (HasLapsed) and shows the «term» badge, with no «visits left» fact and no second badge.
    [Fact]
    public void AnActiveMembershipPastItsTerm_ShowsTheTermBadge_NotActive()
    {
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Active", 0,
                new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2020, 2, 1, 0, 0, 0, TimeSpan.Zero), HasLapsed: true))
            .Add(c => c.TenantId, Guid.NewGuid()));

        var state = Assert.Single(cut.FindAll(".mbd-state"));
        Assert.Contains("mbd-state--term", state.ClassList);
        Assert.Empty(cut.FindAll(".mbd-badge"));
        Assert.Single(cut.FindAll(".mbd-row"));
    }

    // Boards MembershipSheet / MembershipSheetSuspended (#10847): the days of the plan's allowance used, under «Чинний до».
    [Theory]
    [InlineData("Active", 3, 7, 4)]
    [InlineData("Suspended", 5, 14, 9)]
    [InlineData("Active", 7, 7, 0)]
    public void APlanWithAPauseAllowance_ShowsTheUsedDaysAndWhatIsLeft_UnderTheTerm(string status, int used, int allowed, int left)
    {
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", status, 3,
                new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), PauseDaysAllowed: allowed, PauseDaysUsed: used))
            .Add(c => c.TenantId, Guid.NewGuid()));

        var rows = cut.FindAll(".mbd-row");
        var pause = Assert.Single(rows, r => r.QuerySelector(".mbd-row-tx")!.TextContent.Trim() == "Pause");
        Assert.Same(rows[^1], pause);
        Assert.Equal($"Used {used} of {allowed} days · {left} left", pause.QuerySelector(".mbd-row-rt")!.TextContent.Trim());
    }

    [Fact]
    public void AMembershipWhosePlanSellsNoPause_HasNoPauseRow()
    {
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Active", 3,
                new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), PauseDaysAllowed: 0))
            .Add(c => c.TenantId, Guid.NewGuid()));

        Assert.DoesNotContain("Pause", cut.Markup);
    }

    [Fact]
    public void AMembershipWithoutAPauseRule_HasNoPauseRow()
    {
        var cut = RenderDetail("Suspended", remaining: 3);

        Assert.DoesNotContain("Pause", cut.Markup);
    }

    [Fact]
    public void ASpentMembership_CarriesTheSpentBadge_AndAnActiveOneWithVisitsDoesNot()
    {
        var spent = RenderDetail("Active", remaining: 0);
        var live = RenderDetail("Active", remaining: 3);

        var badge = Assert.Single(spent.FindAll(".mbd-badge"));
        Assert.Contains("mbd-badge--wait", badge.ClassList);
        Assert.Empty(live.FindAll(".mbd-badge"));
    }

    // Boards (#10099): «Ірина Мороз · Простір Дихання» under the plan title — the client alone until the space's name is read.
    [Fact]
    public void TheLineUnderTheTitle_IsTheClient_AndTheSpaceOnceItsNameIsRead()
    {
        var cut = RenderDetail("Active", remaining: 3);

        Assert.Equal("Daria Koval", cut.Find(".mbd-hero-line").TextContent.Trim());
    }

    [Fact]
    public void VisitsLeft_OfTheTotal_WhenTheTakenOnesAreKnown()
    {
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Active", 2,
                ValidFrom, ValidUntil, ConsumedVisits: 6))
            .Add(c => c.TenantId, Guid.NewGuid()));

        Assert.Equal("2 of 8", cut.FindAll(".mbd-row")[1].QuerySelector(".mbd-row-rt")!.TextContent.Trim());
    }

    [Fact]
    public void VisitsLeft_IsAFact_OnlyWhileActive()
    {
        Assert.Equal(2, RenderDetail("Active", remaining: 3).FindAll(".mbd-row").Count);
        Assert.Single(RenderDetail("Suspended", remaining: 3).FindAll(".mbd-row"));
    }

    // #6736 — an unlimited membership stores 0 visits by construction; it is not spent and never reads «0».
    [Fact]
    public void AnUnlimitedMembership_IsNeverSpent_AndReadsUnlimitedNotZero()
    {
        var cut = RenderDetail("Active", remaining: 0, unlimited: true);

        Assert.Contains("mbd-state--ok", Assert.Single(cut.FindAll(".mbd-state")).ClassList);
        Assert.Empty(cut.FindAll(".mbd-badge"));
        var visits = cut.FindAll(".mbd-row")[1];
        Assert.DoesNotContain("0", visits.QuerySelector(".mbd-row-rt")!.TextContent);
        Assert.Equal("Unlimited", visits.QuerySelector(".mbd-row-rt")!.TextContent.Trim());
    }

    // Boards MembershipSheet / MembershipSheetSuspended (#8676, #10079): active — «Редагувати · Призупинити», suspended — «Редагувати · Відновити»; no reason field, no dialog.
    // A fixed term far ahead: the sheet reads «lapsed» from ValidUntil against the clock, so a membership that must stay active needs a date that cannot pass.
    // #13667, boards MembershipSheetShared / MembershipMemberRemove.
    private IRenderedComponent<MembershipDetail> RenderShared(IMembershipAdminClient client, Guid tenant, Guid membership)
    {
        Services.AddScoped(_ => client);
        return Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(membership, Guid.NewGuid(), "Iryna Moroz", "Family · 8", "Active", 6, ValidFrom, ValidUntil))
            .Add(c => c.TenantId, tenant));
    }

    private static SpaceMembershipMembers Family(Guid child) => new(4,
    [
        new SpaceMemberRow(Guid.NewGuid(), "Iryna Moroz", IsOwner: true, IsChild: false, Visits: 2),
        new SpaceMemberRow(child, "Marko Moroz", IsOwner: false, IsChild: true, Visits: 1),
    ]);

    [Fact]
    public void ASharedMembership_ListsItsPeople_WithWhatEachDrew_AndAKeyWhileASeatIsFree()
    {
        var client = Substitute.For<IMembershipAdminClient>();
        var membership = Guid.NewGuid();
        client.GetMembersAsync(Arg.Any<TenantId>(), membership, Arg.Any<CancellationToken>()).Returns(Family(Guid.NewGuid()));

        var cut = RenderShared(client, Guid.NewGuid(), membership);

        Assert.Equal("People · 2 of 4", cut.Find("[data-group=members] .mbd-members-cap span").TextContent.Trim());
        Assert.Equal(["2", "1 ›"], cut.FindAll(".mbd-member-count").Select(c => c.TextContent.Trim()));
        Assert.Single(cut.FindAll("[data-member] a"));
        Assert.Single(cut.FindAll("[data-action=add-member]"));
    }

    [Fact]
    public async Task APressOnAMember_Asks_AndOnlyTheConfirmationRemoves()
    {
        var client = Substitute.For<IMembershipAdminClient>();
        var (tenant, membership, child) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        client.GetMembersAsync(Arg.Any<TenantId>(), membership, Arg.Any<CancellationToken>()).Returns(Family(child));
        var cut = RenderShared(client, tenant, membership);

        await cut.Find("[data-member] a").ClickAsync(new());

        Assert.Contains("Marko Moroz", cut.Find(".mbd-confirm-text").TextContent);
        await client.DidNotReceiveWithAnyArgs().RemoveMemberAsync(default, default, default, default);

        await cut.Find("[data-action=confirm-remove] button").ClickAsync(new());

        await client.Received(1).RemoveMemberAsync(new TenantId(tenant), membership, child, Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll(".mbd-confirm-text"));
    }

    [Fact]
    public void APersonalMembership_HasNoPeopleBlock()
    {
        var cut = RenderDetail("Active", remaining: 3);

        Assert.Empty(cut.FindAll("[data-group=members]"));
    }

    private static readonly DateTimeOffset ValidFrom = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ValidUntil = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private IReadOnlyList<DockKey> DockKeys() => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    [Fact]
    public void Active_DockHasEditAndAnImmediatePause_AndNoReasonField()
    {
        var cut = RenderDetail("Active", remaining: 3);

        Assert.Equal(["Edit", "Suspend"], DockKeys().Skip(1).Select(k => k.Label).ToArray());
        Assert.Equal("pause", DockKeys()[^1].IconName);
        Assert.Equal(DockKeyKind.Danger, DockKeys()[^1].Kind);
        Assert.Empty(cut.FindAll("input"));
    }

    [Fact]
    public void Suspended_DockHasEditAndResume_NotSuspend()
    {
        RenderDetail("Suspended", remaining: 3);

        Assert.Equal(["Edit", "Resume"], DockKeys().Skip(1).Select(k => k.Label).ToArray());
        Assert.Equal("play", DockKeys()[^1].IconName);
        Assert.Equal(DockKeyKind.Primary, DockKeys()[^1].Kind);
    }

    [Fact]
    public async Task Pause_CallsTheClientAtOnce_WithTheManualCode()
    {
        var client = Services.GetRequiredService<IMembershipAdminClient>();
        var called = false;
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Active", 3,
                ValidFrom, ValidUntil))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnSuspended, () => called = true));

        await cut.InvokeAsync(() => DockKeys()[^1].OnClick.InvokeAsync());

        await client.Received(1).SuspendMembershipAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), "studio.manual", Arg.Any<CancellationToken>());
        Assert.True(called);
    }

    [Fact]
    public async Task Resume_CallsTheClientAndTellsTheFeed()
    {
        var client = Services.GetRequiredService<IMembershipAdminClient>();
        var called = false;
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Suspended", 3,
                ValidFrom, ValidUntil))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnResumed, () => called = true));

        await cut.InvokeAsync(() => DockKeys()[^1].OnClick.InvokeAsync());

        await client.Received(1).ResumeMembershipAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        Assert.True(called);
    }

    // D52-M6 (#9907) — the two groups under the facts; the usage client is a double, the sheet is the real one.
    private IRenderedComponent<MembershipDetail> RenderWithUsage(MembershipUsage? usage, bool unlimited = false)
    {
        var client = Substitute.For<IMembershipUsageClient>();
        client.GetAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(usage);
        Services.AddScoped(_ => client);
        return RenderDetail("Active", remaining: 2, unlimited: unlimited);
    }

    private static MembershipUsageRow Row(string title, int daysFromNow, MembershipUsageState state) =>
        new(Guid.NewGuid(), title, new DateTimeOffset(2030, 1, 10, 15, 0, 0, TimeSpan.Zero).AddDays(daysFromNow), "Олена Коваль", "Зал 1", state);

    [Fact]
    public void TheTwoGroups_AreDrawnInTheBoardOrder_WithTheirCaptions()
    {
        var cut = RenderWithUsage(new MembershipUsage(
            [Row("Хатха", 2, MembershipUsageState.Planned)],
            [Row("Віньяса", -3, MembershipUsageState.Attended), Row("Хатха", -8, MembershipUsageState.MissedCharged)],
            Total: 8));

        var groups = cut.FindAll(".mbd-usage");
        Assert.Equal(["planned", "used"], groups.Select(g => g.GetAttribute("data-group")));
        Assert.Equal("Planned · 1", groups[0].QuerySelector(".mbd-usage-cap")!.TextContent);
        Assert.Equal("Used · 2 of 8", groups[1].QuerySelector(".mbd-usage-cap")!.TextContent);
        Assert.Equal(2, groups[1].QuerySelectorAll(".mbd-usage-row").Length);
    }

    [Fact]
    public void AnUnlimitedMembership_CountsClasses_NotAnOfTotal()
    {
        var cut = RenderWithUsage(new MembershipUsage([], [Row("Хатха", -1, MembershipUsageState.Attended)], Total: null), unlimited: true);

        Assert.Equal("Used · 1 classes", cut.Find(".mbd-usage-cap").TextContent);
    }

    [Fact]
    public void ARow_OpensItsClass_AndTellsWhatHappenedToTheVisit()
    {
        var attended = Row("Віньяса", -3, MembershipUsageState.Attended);
        var missed = Row("Хатха", -8, MembershipUsageState.MissedCharged);
        var cut = RenderWithUsage(new MembershipUsage([], [attended, missed], Total: 8));

        var links = cut.FindAll(".mbd-usage-link");
        Assert.Equal($"/me/event/{attended.SlotId}", links[0].GetAttribute("href"));
        Assert.Equal("came", links[0].QuerySelector(".mbd-usage-state")!.TextContent);
        Assert.Contains("mbd-usage-state--missed", links[1].QuerySelector(".mbd-usage-state")!.ClassList);
        Assert.Equal("missed · charged", links[1].QuerySelector(".mbd-usage-state")!.TextContent);
        Assert.Contains("Олена Коваль · Зал 1", links[0].TextContent);
    }

    [Fact]
    public void AGroupWithNoClasses_IsNotDrawn_AndAMembershipWithNoReadHasNoGroups()
    {
        var onlyPlanned = RenderWithUsage(new MembershipUsage([Row("Хатха", 2, MembershipUsageState.Planned)], [], Total: 8));
        Assert.Equal(["planned"], onlyPlanned.FindAll(".mbd-usage").Select(g => g.GetAttribute("data-group")));
        Assert.Empty(onlyPlanned.FindAll(".mbd-usage-state"));
    }
}
