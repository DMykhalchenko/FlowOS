using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #6299 — «Клієнти», «Абонементи», «Товари» and «Замовлення» left the Teacher facet (studio business, the
// #6273 ruling). The account that had them on Teacher is a studio owner, who also holds Host, so a link to
// one of them opened while wearing Teacher must put the Host hat on rather than land on a ring without it.
// No alias carries this — aliases are reserved for folds — so FeedPage's facet switch is the whole promise.
public sealed class FeedPageStudioBusinessCellsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageStudioBusinessCellsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Theory]
    [InlineData(FeedGroupPolicy.ClientsId)]
    [InlineData(FeedGroupPolicy.MembershipsId)]
    [InlineData(FeedGroupPolicy.OrdersId)]
    public void RequestedStudioBusinessCell_ForTheOwnerOfASpace_IsReadUnderTheHostView(string groupId)
    {
        var store = new PolicyFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={groupId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        // D52-N1 / #9332: the owner of a space (who also teaches) has the Host view by default — no lens, nothing to switch.
        cut.WaitForAssertion(() => Assert.Contains(store.RolesAsked, r => r.Contains(FlowOSRoles.Host)), Wait);
    }

    // D52-K4/K5a: «Абонементи» hands its one action — «Новий абонемент» — to the dock's «Дії» column and to a round key in the head (≥ 1024 px) from ONE list; the row on top of the list is marked for the stylesheet to hide.
    [Fact]
    public void MembershipsCell_RegistersNewMembership_AsTheCreateAction_AndDrawsItsHeadKey()
    {
        Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());
        var store = new PolicyFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        var state = Services.GetRequiredService<ShellActionsState>();
        cut.WaitForAssertion(() => Assert.NotNull(state.Current), Wait);
        var action = Assert.Single(state.Current!.Actions);
        Assert.True(action.Create);
        // #10946 — the action opens the sheet MembershipIssue over the cell; it is no longer a link to a page.
        Assert.Null(action.Href);
        Assert.True(action.OnClick.HasDelegate);
        Assert.Empty(cut.FindAll(".mis"));
        cut.InvokeAsync(() => action.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mis")), Wait);
        Assert.Empty(cut.FindAll(".asr"));
    }

    // DEC-329 S3 / board SwipePlans (#10079): an active membership swipes to «Продовжити» + «Пауза», a suspended one to «Відновити»; the pause runs at once.
    [Fact]
    public async Task MembershipRows_SwipeToExtendAndPause_OrToResume_AndPauseRunsAtOnce()
    {
        var active = MembershipRow("Active", FarFuture);
        var suspended = MembershipRow("Suspended", FarFuture);
        var client = Substitute.For<IMembershipAdminClient>();
        Services.AddScoped(_ => client);
        var store = new PolicyFeedStore { MembershipRows = [active, suspended] };
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fsr-key").Count), Wait);
        var labels = cut.FindAll(".fsr-key").Select(k => k.TextContent.Trim()).Order().ToArray();
        Assert.Equal(["Extend", "Pause", "Resume"], labels);

        await cut.InvokeAsync(() => cut.FindAll(".fsr-key").Single(k => k.TextContent.Trim() == "Pause").Click());

        await client.Received(1).SuspendMembershipAsync(Arg.Any<TenantId>(), active.Membership.MembershipId, "studio.manual", Arg.Any<CancellationToken>());
        await client.DidNotReceive().ResumeMembershipAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // A membership whose term is over can still be extended, not paused: the domain refuses suspending an expired one, and a key that cannot succeed is a lie (#2506).
    [Fact]
    public void LapsedMembershipRow_SwipesToExtendOnly()
    {
        var lapsed = MembershipRow("Active", FarFuture);
        var lapsedView = lapsed.Membership with { HasLapsed = true };
        Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());
        var store = new PolicyFeedStore { MembershipRows = [lapsed with { Membership = lapsedView }] };
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsr-key")), Wait);
        Assert.Equal("Extend", cut.Find(".fsr-key").TextContent.Trim());
    }

    // D52-X6 (#11183) — a row that is a link at the end of a list goes under the dock: the «Абонементи» list ends with its last membership, and the kinds are reached from Меню → Простір.
    [Fact]
    public void MembershipsCell_ListEndsWithItsLastRow_NoKindsLinkAtTheEnd()
    {
        var row = MembershipRow("Active", FarFuture);
        Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore { MembershipRows = [row] });
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd .fd-item")), Wait);
        Assert.Empty(cut.FindAll(".mkl"));
    }

    // D52-X39 (#11551), board FeedMembershipsGift — the gifts waiting to be activated stand above the memberships; a cell that holds only gifts is not an empty cell.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnactivatedGifts_StandAboveTheMemberships_AndACellWithOnlyGiftsIsNotEmpty(bool withMembership)
    {
        var client = Substitute.For<IMembershipAdminClient>();
        client.GetUnactivatedGiftsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(
            [new TenantGiftView(Guid.NewGuid(), "Maria", "Olena Koval", "8 classes", 8, false, new DateTimeOffset(2099, 5, 26, 12, 0, 0, TimeSpan.Zero))]);
        Services.AddScoped(_ => client);
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore { MembershipRows = withMembership ? [MembershipRow("Active", FarFuture)] : [] });
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mgift-row")), Wait);
        Assert.Equal("1", cut.Find(".mgift-count").TextContent);
        Assert.Equal("Maria · a gift from: Olena Koval", cut.Find(".mgift-name").TextContent);
        Assert.Equal("8 classes · valid until 26 May 2099", cut.Find(".mgift-meta").TextContent);
        Assert.Equal("not activated", cut.Find(".mgift-state").TextContent);
        // Nothing to press: the board draws no action on a gift.
        Assert.Empty(cut.FindAll(".mgift-row button, .mgift-row a"));
        Assert.Empty(cut.FindAll(".fd-empty"));
        if (withMembership)
            Assert.True(cut.Markup.IndexOf("mgift-row", StringComparison.Ordinal) < cut.Markup.IndexOf("fd-item", StringComparison.Ordinal));
    }

    [Fact]
    public void AGiftReadThatFails_LeavesTheCellItsMemberships()
    {
        var client = Substitute.For<IMembershipAdminClient>();
        client.GetUnactivatedGiftsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<TenantGiftView>>(new TimeoutException()));
        Services.AddScoped(_ => client);
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore { MembershipRows = [MembershipRow("Active", FarFuture)] });
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd .fd-item")), Wait);
        Assert.Empty(cut.FindAll(".mgift"));
    }

    // D52-X39d (#11551), board FeedMembershipsGiftReturned — the gifts whose money went back close the cell: the last item of its list when it draws one, after the other groups when it does not.
    [Theory]
    [InlineData("list")]
    [InlineData("expiring only")]
    [InlineData("nothing else")]
    public void ReturnedGifts_CloseTheCell_AndACellWithOnlyThemIsNotEmpty(string holds)
    {
        var client = Substitute.For<IMembershipAdminClient>();
        client.GetReturnedGiftsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(
            [new TenantReturnedGiftView(Guid.NewGuid(), "Maria", "Olena Koval", "8 classes", 8, false,
                new DateTimeOffset(2098, 11, 26, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2099, 5, 27, 12, 0, 0, TimeSpan.Zero))]);
        Services.AddScoped(_ => client);
        MembershipFeedItem[] rows = holds switch
        {
            "list" => [MembershipRow("Active", FarFuture)],
            "expiring only" => [MembershipRow("Active", FarFuture, expiring: true)],
            _ => [],
        };
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore { MembershipRows = [.. rows] });
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mgift--returned .mgift-row")), Wait);
        Assert.Equal("Gifts · returned", cut.Find(".mgift-title").TextContent);
        Assert.Equal("1", cut.Find(".mgift-count").TextContent);
        Assert.Equal("Maria · a gift from: Olena Koval", cut.Find(".mgift-name").TextContent);
        Assert.Equal("8 classes · paid 26 November 2098 · returned 27 May 2099", cut.Find(".mgift-meta").TextContent);
        Assert.Equal("returned", cut.Find(".mgift-state").TextContent);
        Assert.Empty(cut.FindAll(".mgift-row button, .mgift-row a"));
        Assert.Empty(cut.FindAll(".fd-empty"));
        var returnedAt = cut.Markup.IndexOf("mgift--returned", StringComparison.Ordinal);
        if (holds == "list")
        {
            Assert.Single(cut.FindAll(".fd .mgift--returned"));
            Assert.True(cut.Markup.LastIndexOf("fd-item", StringComparison.Ordinal) < returnedAt);
        }
        else
        {
            Assert.Empty(cut.FindAll(".fd"));
        }

        // A cell with no list ends with the lead-out that lets its last group scroll clear of the dock; a list brings its own.
        Assert.Equal(holds == "list" ? 0 : 1, cut.FindAll(".fd-ct-lead").Count);
        if (holds != "list")
            Assert.True(returnedAt < cut.Markup.IndexOf("fd-ct-lead", StringComparison.Ordinal));

        if (holds == "expiring only")
            Assert.True(cut.Markup.IndexOf("mexp", StringComparison.Ordinal) is var group && group >= 0 && group < returnedAt);
    }

    [Fact]
    public void AReturnedGiftReadThatFails_LeavesTheOpenGiftsAndTheMemberships()
    {
        var client = Substitute.For<IMembershipAdminClient>();
        client.GetUnactivatedGiftsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(
            [new TenantGiftView(Guid.NewGuid(), "Maria", "Olena Koval", "8 classes", 8, false, FarFuture)]);
        client.GetReturnedGiftsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<TenantReturnedGiftView>>(new TimeoutException()));
        Services.AddScoped(_ => client);
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore { MembershipRows = [MembershipRow("Active", FarFuture)] });
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd .fd-item")), Wait);
        Assert.Single(cut.FindAll(".mgift-row"));
        Assert.Empty(cut.FindAll(".mgift--returned"));
    }

    // #10946 — `?issue=true&for=<student>` (the retired /admin/memberships/new, the «Видати абонемент» of a student's card) opens the sheet «Новий абонемент» with that student chosen.
    [Fact]
    public void IssueLink_OpensTheSheet_WithTheStudentChosen()
    {
        var student = Guid.NewGuid();
        var crm = Substitute.For<FlowOS.Web.CRM.ICrmAdminClient>();
        crm.GetClientAsync(Arg.Any<TenantId>(), student, Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Modules.CRM.Application.Queries.ClientDto(student, "Катерина", "Кравець", "k@example.com", null, "Active", GdprConsentGiven: true, IsErased: false));
        Services.AddScoped(_ => crm);
        Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}&issue=true&for={student}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mis")), Wait);
        cut.WaitForAssertion(() => Assert.Contains("Катерина", cut.Find(".mis").TextContent), Wait);
    }

    // A fixed term far ahead: whether a row has lapsed is the view's own flag, never the clock of the test.
    private static readonly DateTimeOffset FarFuture = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static MembershipFeedItem MembershipRow(string status, DateTimeOffset validUntil, bool expiring = false) => new(
        new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", status, 5, validUntil.AddDays(-60), validUntil, IsExpiring: expiring),
        "Daria Koval");

    private static ClaimsPrincipal StudioOwner() => new(new ClaimsIdentity(
    [
        new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
        new Claim(ClaimTypes.Role, FlowOSRoles.Host),
    ], "test"));

    // Binds exactly the cells FeedGroupPolicy.Resolve gives the requested roles, each empty — the question
    // here is which ring carries the cell, and only the real policy can answer it.
    private sealed class PolicyFeedStore : IActiveFeedStore
    {
        public List<IReadOnlyCollection<string>> RolesAsked { get; } = [];

        // What the «Абонементи» cell lists; every other cell stays empty.
        public IReadOnlyList<IEventFeedItem> MembershipRows { get; init; } = [];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            lock (RolesAsked)
                RolesAsked.Add([.. roles]);
            return Task.FromResult<IReadOnlyList<FeedGroup>>(
            [
                .. FeedGroupPolicy.Resolve(roles).Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role,
                    (_, _) => Task.FromResult(d.Id == FeedGroupPolicy.MembershipsId ? MembershipRows : []))),
            ]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
