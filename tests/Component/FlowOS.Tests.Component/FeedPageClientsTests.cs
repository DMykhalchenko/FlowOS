using System.Reflection;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Feed;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2973 — «Клієнти»: a row opens ClientDetail in the feed's master-detail pane, and closing it must give
// the drum back. It did not: ClearSelection nulled every selection field except _selectedClient, and
// DetailOpen is a disjunction over all of them — so one opened client card pinned the pane open for the
// rest of the circuit, taking every later sheet down with it. The close test below is the regression.
public sealed class FeedPageClientsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPageClientsTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        ClientDto client, bool deepLinked = false, string? query = null, bool segments = false, bool created = false)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ClientsOnlyFeedStore([Item(client)], segments));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<ICrmAdminClient>(_ => new FakeCrmAdminClient(client));

        // Registrations must all be in place before the first service is resolved, so the deep link is
        // navigated here rather than by the test body.
        if (deepLinked)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?client={client.Id}");
        else if (created)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group=clients&created={client.Id}");
        else if (query is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?q={Uri.EscapeDataString(query)}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // Board DeskStudents (#8286 7c): the roster's segments are a strip of text tabs — the sub-view axis itself, every tab with its count (a zero is an answer), one of them active.
    [Fact]
    public void TheSegments_AreAStripOfTabsWithCounts_AndTappingOneMakesItActive()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), query: null, segments: true);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".me-clients-segments .fgb-count").Count));   // loaded: the positive half
        Assert.Equal(4, cut.FindAll(".me-clients-segments .fgb-tab").Count);
        Assert.Equal(cut.FindAll(".me-clients-segments .fgb-tab")[0].TextContent, cut.Find(".me-clients-segments .fgb-tab--active").TextContent);   // opens on «Усі» (D52-X2)

        cut.FindAll(".me-clients-segments .fgb-tab")[3].Click();

        cut.WaitForAssertion(() => Assert.Equal(
            cut.FindAll(".me-clients-segments .fgb-tab")[3].TextContent, cut.Find(".me-clients-segments .fgb-tab--active").TextContent));
        Assert.Equal("1", cut.FindAll(".me-clients-segments .fgb-tab")[0].QuerySelector(".fgb-count")!.TextContent.Trim());
    }

    // D52-C8 (#8849, boards FeedClientsCreated / DeskFeedClientsCreated): a form returns to the roster naming the person it just added; that row is drawn highlighted, no other is.
    [Fact]
    public void ThePersonJustAdded_IsHighlighted()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), created: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row--created")));
    }

    [Fact]
    public void ARosterWithNoNamedPerson_HasNoHighlight()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Empty(cut.FindAll(".ct-row--created"));
    }

    [Fact]
    public void TappingRow_OpensClientDetail()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        cut.Find(".ct-row").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));
    }

    // #3373 — RelationshipStartedAt is always in the past, so every row's EndUtc is always in the past too:
    // without Stream="true" every single client row would carry the «Відбулося» past-mark, distinguishing
    // nothing. The drum itself stays (unlike the student living stream, #3334) — only the mark is suppressed.
    // Board DeskStudents (owner 2026-10-22, #8286 step 1): the cell is the table of «Учні» across the column, not a drum of cards — so a row carries no card chrome and no past mark at all.
    [Fact]
    public void ClientRow_IsATableRow_WithNoCardChrome_AndNoPastMark()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));      // the positive half: the row is there
        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-card--clickable"));
    }

    // Only the columns that have data (the owner: «пустые колонки не рисуй»): the student and the state (a row with no origin has no «Звідки» column either). «Останнє» and «Відв.» wait for their readers.
    [Fact]
    public void TheTable_DrawsOnlyTheColumnsThatHaveData()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Equal(["Student", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
        Assert.Empty(cut.FindAll("[role=row], [role=cell], [role=columnheader]"));   // a row is a button with its own text; no table roles on it
    }

    // «Звідки» (D27-S1, #8286 step 3): the column appears once a row carries an origin; a row whose origin is unknown has an empty cell — no chip, never a guess.
    [Fact]
    public void TheOriginColumn_IsDrawn_WhenARowHasAnOrigin_AndAnUnknownOneIsLeftEmpty()
    {
        var booked = Client("Анна", "Шевчук") with { Origin = "Booking" };
        var cut = RenderFeed(booked, Client("Леся", "Коваленко"), Substitute.For<IHostPaymentClient>());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        Assert.Equal(["Student", "From", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
        var rows = cut.FindAll(".ct-row");
        var anna = rows.Single(r => r.TextContent.Contains("Анна"));
        var lesia = rows.Single(r => r.TextContent.Contains("Леся"));

        Assert.Equal("booking", anna.QuerySelector(".ct-origin .ct-chip")!.TextContent.Trim());
        Assert.NotNull(lesia.QuerySelector(".ct-origin"));          // the cell is there, so the columns line up
        Assert.Empty(lesia.QuerySelectorAll(".ct-chip"));           // and holds nothing
    }

    // The column follows the whole loaded list, not the rows a search leaves: a search that matches only a client with no origin keeps the column (and its empty cell) rather than reflowing the table.
    [Fact]
    public void ASearchThatLeavesOnlyAnOriginlessClient_KeepsTheOriginColumn()
    {
        var booked = Client("Анна", "Шевчук") with { Origin = "Booking" };
        var cut = RenderFeed(booked, Client("Леся", "Коваленко"), Substitute.For<IHostPaymentClient>(), query: "Леся");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Contains("Леся", cut.Find(".ct-row").TextContent);
        Assert.Equal(["Student", "From", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
        Assert.Empty(cut.FindAll(".ct-chip"));
    }

    // «Останнє» and «Відв.» (D27-S3, #8286 step 4): drawn once a row carries a visit summary; a person who never came has empty cells — no zero, no dash.
    [Fact]
    public void TheVisitColumns_AreDrawn_WhenARowHasVisits_AndAPersonWhoNeverCameIsLeftEmpty()
    {
        UseVisitsClock();
        var anna = Client("Анна", "Шевчук");
        var lesia = Client("Леся", "Коваленко");
        var cut = RenderFeed([Item(anna, new ClientVisitSummary(VisitsNow.AddDays(-60), VisitsNow.AddHours(-2), 23)), Item(lesia)]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        Assert.Equal(["Student", "Last", "Visits", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
        var rows = cut.FindAll(".ct-row");
        var annaRow = rows.Single(r => r.TextContent.Contains("Анна"));
        var lesiaRow = rows.Single(r => r.TextContent.Contains("Леся"));

        Assert.Equal("today", annaRow.QuerySelector(".ct-last")!.TextContent.Trim());
        Assert.Equal("23", annaRow.QuerySelector(".ct-visits")!.TextContent.Trim());
        Assert.Equal(string.Empty, lesiaRow.QuerySelector(".ct-last")!.TextContent.Trim());     // the cells are there, so the columns line up
        Assert.Equal(string.Empty, lesiaRow.QuerySelector(".ct-visits")!.TextContent.Trim());   // and hold nothing — not a 0
    }

    // The board writes «сьогодні», «вчора», then «пт, 9 жовт.»; a day is the STUDIO's calendar day, and another year gets its year.
    [Fact]
    public void TheLastVisit_ReadsTodayYesterdayThenTheDate()
    {
        UseVisitsClock();
        var cut = RenderFeed(
        [
            Item(Client("Анна", "Шевчук"), new ClientVisitSummary(VisitsNow.AddDays(-1), VisitsNow.AddDays(-1), 1)),
            Item(Client("Тетяна", "Гнатюк"), new ClientVisitSummary(VisitsNow.AddDays(-14), VisitsNow.AddDays(-14), 6)),
            Item(Client("Оксана", "Ткач"), new ClientVisitSummary(VisitsNow.AddYears(-1), VisitsNow.AddYears(-1), 2)),
        ]);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ct-row").Count));
        string Last(string name) => cut.FindAll(".ct-row").Single(r => r.TextContent.Contains(name)).QuerySelector(".ct-last")!.TextContent.Trim();

        Assert.Equal("yesterday", Last("Анна"));
        Assert.Equal(VisitsNow.AddDays(-14).ToString("ddd, d MMM", System.Globalization.CultureInfo.CurrentCulture), Last("Тетяна"));
        Assert.EndsWith(VisitsNow.AddYears(-1).Year.ToString(System.Globalization.CultureInfo.CurrentCulture), Last("Оксана"));
    }

    // A sealed class whose slot was moved to a day after today is not «сьогодні» — it is drawn as the date it has.
    [Fact]
    public void ALastVisitAfterToday_IsDrawnAsItsDate_NotAsToday()
    {
        UseVisitsClock();
        var cut = RenderFeed([Item(Client("Анна", "Шевчук"), new ClientVisitSummary(VisitsNow.AddDays(3), VisitsNow.AddDays(3), 1))]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        var cell = cut.Find(".ct-last").TextContent.Trim();
        Assert.NotEqual("today", cell);
        Assert.Equal(VisitsNow.AddDays(3).ToString("ddd, d MMM", System.Globalization.CultureInfo.CurrentCulture), cell);
    }

    // Like «Звідки»: the columns follow the whole loaded list, so a search that leaves only a person who never came does not reflow the table.
    [Fact]
    public void ASearchThatLeavesOnlyAPersonWhoNeverCame_KeepsTheVisitColumns()
    {
        UseVisitsClock();
        var cut = RenderFeed(
            [Item(Client("Анна", "Шевчук"), new ClientVisitSummary(VisitsNow.AddDays(-5), VisitsNow.AddDays(-5), 3)), Item(Client("Леся", "Коваленко"))],
            query: "Леся");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Equal(["Student", "Last", "Visits", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
    }

    [Fact]
    public void WithNoVisitAtAll_TheVisitColumnsAreNotDrawn()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Empty(cut.FindAll(".ct-last, .ct-visits, .ct-h--last, .ct-h--visits"));
    }

    // «Today» of the column is the STUDIO's (StudioTime.Today), so the test pins THAT clock, not a TimeProvider of its own.
    private void UseVisitsClock() =>
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedClock(VisitsNow)));

    private static readonly DateTimeOffset VisitsNow = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(IReadOnlyList<ClientFeedItem> items, string? query = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ClientsOnlyFeedStore(items));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<ICrmAdminClient>(_ => new FakeCrmAdminClient([.. items.Select(i => i.Client)]));

        if (query is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?q={Uri.EscapeDataString(query)}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // #8286 step 6a — the line under the name: the membership the person would draw on, or «Разові» when the read worked and found none.
    [Fact]
    public void TheMembershipLine_NamesThePlanAndTheDay_AndAnAccountHolderWithNoneIsPayAsYouGo()
    {
        var anna = Client("Анна", "Шевчук") with { LinkedActorId = Guid.NewGuid() };
        var lesia = Client("Леся", "Коваленко") with { LinkedActorId = Guid.NewGuid() };
        var until = new DateOnly(2026, 12, 1);
        var cut = RenderFeed([Item(anna, new ClientMembershipSummary("8 classes", until, EndsSoon: false), isNew: false), Item(lesia)]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        var rows = cut.FindAll(".ct-row");
        Assert.Contains("8 classes · until", rows.Single(r => r.TextContent.Contains("Анна")).QuerySelector(".ct-sub")!.TextContent);
        Assert.Equal("Pay as you go", rows.Single(r => r.TextContent.Contains("Леся")).QuerySelector(".ct-sub")!.TextContent.Trim());
    }

    // #13597 — a visit-counted membership says what is left in place of the last day.
    [Fact]
    public void TheMembershipLine_OfAVisitCountedOne_SaysWhatIsLeft()
    {
        var anna = Client("Анна", "Шевчук") with { LinkedActorId = Guid.NewGuid() };
        var cut = RenderFeed([Item(anna, new ClientMembershipSummary("8 classes", new DateOnly(2026, 12, 1), EndsSoon: false, RemainingVisits: 5), isNew: false)]);

        cut.WaitForAssertion(() => Assert.Equal("8 classes · 5 left", cut.Find(".ct-row .ct-sub").TextContent.Trim()));
    }

    // #13596 — board DeskStudents: the space's section row stays on «Учні», with «Учні» current.
    [Fact]
    public void TheStudentsCell_DrawsTheSpaceSectionRow_WithItselfCurrent()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), query: null, segments: true);

        cut.WaitForAssertion(() =>
        {
            var row = cut.FindComponent<SpaceSectionNav>();
            Assert.Equal("clients", row.Instance.Current);
            Assert.NotEmpty(cut.FindAll("h1.me-feed-title--sectioned"));
        });
    }

    // The state word, one per row: «Запросити» for no account, else «ending» (a membership within the window), else «new».
    [Fact]
    public void TheStateWord_IsInviteThenEndingThenNew()
    {
        var noAccount = Client("Ірина", "Мельник");
        var ending = Client("Анна", "Шевчук") with { LinkedActorId = Guid.NewGuid() };
        var fresh = Client("Леся", "Коваленко") with { LinkedActorId = Guid.NewGuid() };
        var plain = Client("Олег", "Бондар") with { LinkedActorId = Guid.NewGuid() };
        var soon = new ClientMembershipSummary("8 classes", new DateOnly(2026, 10, 26), EndsSoon: true);
        var cut = RenderFeed([Item(noAccount, null, isNew: true), Item(ending, soon, isNew: true), Item(fresh, null, isNew: true), Item(plain, null, isNew: false)]);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ct-row").Count));
        string State(string name) => cut.FindAll(".ct-row").Single(r => r.TextContent.Contains(name)).QuerySelector(".ct-state")!.TextContent.Trim();
        Assert.Equal("Invite", State("Ірина"));
        Assert.Equal("ending", State("Анна"));
        Assert.Equal("new", State("Леся"));
        Assert.Equal(string.Empty, State("Олег"));
    }

    // #8286 step 6a — the narrowing of the table (D27-S7): each option names how many of the WHOLE roster it holds, and the rows follow the pick.
    [Fact]
    public async Task TheNoAccountFilter_CountsTheRoster_AndNarrowsTheRowsToThosePeople()
    {
        var guest = Client("Ірина", "Мельник");
        var member = Client("Анна", "Шевчук") with { LinkedActorId = Guid.NewGuid() };
        var cut = RenderFeed([Item(guest), Item(member)]);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));

        // `cut` is the CascadingValue wrapper: a render of the child FeedPage does not refresh the wrapper's DOM snapshot, so a click found through it can land on a handler the renderer has
        // already replaced (UnknownEventHandlerId, seen on CI as a 45 s failure — #8754). Each find-and-click is ONE dispatch on the child's own tree.
        var page = cut.FindComponent<FeedPage>();
        await page.InvokeAsync(() => page.Find(".ff-row .ff-pill[data-category=clientflags]").Click());
        await page.InvokeAsync(() =>
        {
            var option = page.FindAll(".ff-pop .ff-option, .ff-pop .ff-chip").Single(o => o.TextContent.Contains("No account"));
            Assert.Contains("· 1", option.TextContent);
            option.Click();
        });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Contains("Ірина", cut.Find(".ct-row").TextContent);
    }

    [Fact]
    public void TheOriginFilter_NarrowsToThePeopleOfThatOrigin()
    {
        var booked = Client("Анна", "Шевчук") with { Origin = "Booking" };
        var typed = Client("Леся", "Коваленко") with { Origin = "Manual" };
        var cut = RenderFeed([Item(booked), Item(typed)]);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));

        cut.Find(".ff-row .ff-pill[data-category=origin]").Click();
        cut.FindAll(".ff-pop .ff-option, .ff-pop .ff-chip").Single(o => o.TextContent.Contains("manual")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Contains("Леся", cut.Find(".ct-row").TextContent);
    }

    // #8286 step 6b — «чекає 250 ₴» outranks the other words: money owed is what the host acts on. Whole hryvnias lose their kopecks, a part keeps them.
    [Fact]
    public void ThePaymentWord_ComesFirst_AndFiltersAndCountsThoseWhoOwe()
    {
        var owes = Client("Анна", "Шевчук");
        var halfOwes = Client("Леся", "Коваленко") with { LinkedActorId = Guid.NewGuid() };
        var clear = Client("Олег", "Бондар") with { LinkedActorId = Guid.NewGuid() };
        var cut = RenderFeed(
        [
            Item(owes) with { Awaiting = new ClientAwaitingPayment(1, 25_000) },
            Item(halfOwes) with { Awaiting = new ClientAwaitingPayment(2, 35_050) },
            Item(clear),
        ]);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ct-row").Count));

        string State(string name) => cut.FindAll(".ct-row").Single(r => r.TextContent.Contains(name)).QuerySelector(".ct-state")!.TextContent.Trim();
        Assert.Equal("awaiting 250 ₴", State("Анна").Replace("\u00A0", " "));          // a person with no account owes: the sum, not «Invite»
        Assert.StartsWith("awaiting 350", State("Леся"));
        Assert.Contains(",50", State("Леся"));

        cut.Find(".ff-row .ff-pill[data-category=clientflags]").Click();
        var option = cut.FindAll(".ff-pop .ff-option, .ff-pop .ff-chip").Single(o => o.TextContent.Contains("Awaiting payment"));
        Assert.Contains("· 2", option.TextContent);
        option.Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        Assert.DoesNotContain(cut.FindAll(".ct-row"), r => r.TextContent.Contains("Олег"));
    }

    private static ClientFeedItem Item(ClientDto client, ClientMembershipSummary? membership, bool isNew) =>
        new(client, $"{client.FirstName} {client.LastName}", "Активний", Membership: membership, Segment: isNew ? ClientSegment.New : null);

    private static ClientFeedItem Item(ClientDto client, ClientVisitSummary? visits) =>
        new(client, $"{client.FirstName} {client.LastName}", "Активний", Visits: visits);

    [Theory]
    [InlineData("Booking", "booking")]
    [InlineData("ConductorPhone", "host by phone")]
    [InlineData("Guest", "guest")]
    [InlineData("Manual", "manual")]
    [InlineData("Membership", "membership")]
    public void EveryOrigin_HasItsOwnChip(string origin, string chip)
    {
        var cut = RenderFeed(Client("Дарія", "Коваль") with { Origin = origin });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Equal(chip, cut.Find(".ct-chip").TextContent.Trim());
    }

    // The control of the test above: a stored value the enum does not know is not shown as text and does not make the column appear. «99» is the case Enum.TryParse alone lets through — only IsDefined stops it.
    [Theory]
    [InlineData("Imported")]
    [InlineData("99")]
    public void AnOriginTheEnumDoesNotKnow_DrawsNoColumnAndNoChip(string origin)
    {
        var cut = RenderFeed(Client("Дарія", "Коваль") with { Origin = origin });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Equal(["Student", "State"], cut.FindAll(".ct-h").Select(h => h.TextContent.Trim()).ToArray());
        Assert.Empty(cut.FindAll(".ct-chip"));
        Assert.DoesNotContain("Feed.ClientsOrigin", cut.Markup);
    }

    [Fact]
    public void APersonWithNoAccount_HasADashedAvatar_TheNoAccountLine_AndInvite_AccountHolderHasNone()
    {
        var withAccount = Client("Анна", "Шевчук") with { LinkedActorId = Guid.NewGuid() };
        var cut = RenderFeed(withAccount, Client("Леся", "Коваленко"), Substitute.For<IHostPaymentClient>());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        var rows = cut.FindAll(".ct-row");
        var anna = rows.Single(r => r.TextContent.Contains("Анна"));
        var lesia = rows.Single(r => r.TextContent.Contains("Леся"));

        Assert.Empty(anna.QuerySelectorAll(".ct-av--none"));
        Assert.Empty(anna.QuerySelectorAll(".ct-sub"));
        Assert.NotEmpty(lesia.QuerySelectorAll(".ct-av--none"));
        Assert.Equal("no account", lesia.QuerySelector(".ct-sub")!.TextContent.Trim());
        Assert.Equal("Invite", lesia.QuerySelector(".ct-state")!.TextContent.Trim());
    }

    // The head: «Учні» (not «Клієнти»), the one action at the top right — «Додати учня» to the create form — and NO «Період» (the segments will be by attendance, D27-K5).
    [Fact]
    public void TheHead_HoldsTheTitle_TheAddAction_AndNoPeriod()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Equal("Students", cut.Find(".me-feed-title").TextContent.Trim());
        var key = Assert.Single(cut.FindAll("button.fha-cell--create"));
        Assert.Equal("Add a student", key.GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".me-feed-add"));
        Assert.Empty(cut.FindAll("[data-category='period']"));
    }

    // A search that matches nobody: the message, not the table's header over no rows. The positive control is the next test's row.
    [Fact]
    public void ASearchThatMatchesNobody_ShowsTheNoResultsMessage_AndNoTable()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), query: "нікого-такого");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-empty-msg")));
        Assert.Equal("Nothing matches your search.", cut.Find(".fd-empty-msg").TextContent.Trim());
        Assert.Empty(cut.FindAll(".ct-row"));
        Assert.Empty(cut.FindAll(".ct-h"));
    }

    [Fact]
    public void ASearchThatMatchesAClient_KeepsTheTable_AndNoMessage()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), query: "Коваль");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        Assert.Empty(cut.FindAll(".fd-empty-msg"));
    }

    // The bug itself: «Назад» left the sheet on screen forever, because the client selection survived it.
    [Fact]
    public async Task ClosingClientDetail_ClosesTheDetailPane()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        cut.Find(".ct-row").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindComponents<ClientDetail>());
            // The pane itself, not only its body: DetailOpen is what the stuck field held true, and
            // `fmd-detail-open` is the class that expression renders.
            Assert.Empty(cut.FindAll(".fmd-detail-open"));
        });
    }

    // The other half of #2973: /admin/crm/{id} redirects here with ?client={id}, and the link is documented
    // as «honoured once». It was not — the guard asked whether a client was open, which is true again the
    // instant the card is closed, so the next feed reload re-opened it and the deep link became a sheet
    // that would not stay shut.
    [Fact]
    public async Task DeepLinkedClient_OpensOnce_AndDoesNotReopenAfterClosing()
    {
        var client = Client("Дарія", "Коваль");
        var cut = RenderFeed(client, deepLinked: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<ClientDetail>()));

        // A reload is what re-opened it: the query parameter is still in the URL. Switching the cell away
        // and back is the cheapest real gesture that reloads — the same reload an edit or a note performs.
        var nav = Services.GetRequiredService<NavigationManager>();
        await cut.InvokeAsync(() => nav.NavigateTo($"/me/feed?group={FeedGroupPolicy.SlotsId}"));
        await cut.InvokeAsync(() => nav.NavigateTo($"/me/feed?group={FeedGroupPolicy.ClientsId}"));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<ClientDetail>()));
    }

    // Board Students (#8286 layer 8): the phone's list is «Давно не були» (days since the last visit, «Написати» for a person with an account) and then the rest by last visit — a person in ONE block, the newest visit first, a person who never came last.
    [Fact]
    public void ThePhoneList_HasTheLongAbsentBlock_ThenTheRestByLastVisit_NobodyTwice()
    {
        UseVisitsClock();
        var person = Guid.NewGuid();
        var gone = Item(Client("Дарина", "Литвин") with { LinkedActorId = person }, new ClientVisitSummary(VisitsNow.AddDays(-80), VisitsNow.AddDays(-34), 9), ClientSegment.Gone);
        var goneNoAccount = Item(Client("Вікторія", "Клименко"), new ClientVisitSummary(VisitsNow.AddDays(-90), VisitsNow.AddDays(-41), 4), ClientSegment.Gone);
        var recent = Item(Client("Анна", "Шевчук"), new ClientVisitSummary(VisitsNow.AddDays(-20), VisitsNow.AddDays(-3), 5), ClientSegment.Walking);
        var yesterday = Item(Client("Ірина", "Мороз"), new ClientVisitSummary(VisitsNow.AddDays(-20), VisitsNow.AddDays(-1), 5), ClientSegment.Walking);
        var never = Item(Client("Леся", "Коваленко"), null, null);
        var cut = RenderFeed([gone, goneNoAccount, recent, never, yesterday]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cp-block").Count));
        var blocks = cut.FindAll(".cp-block");
        Assert.Equal(["Not seen for a while", "2"], blocks[0].QuerySelector(".cp-title")!.Children.Select(c => c.TextContent.Trim()).ToArray());
        Assert.Equal(["Everyone · by last visit", "3"], blocks[1].QuerySelector(".cp-title")!.Children.Select(c => c.TextContent.Trim()).ToArray());

        Assert.Equal(["34 days", "41 days"], blocks[0].QuerySelectorAll(".cp-days").Select(d => d.TextContent.Trim()).ToArray());
        Assert.Single(blocks[0].QuerySelectorAll(".cp-write"));   // only the person with an account has someone to message
        Assert.Equal(["Ірина", "Анна", "Леся"], blocks[1].QuerySelectorAll(".cp-name").Select(n => n.TextContent.Split(' ')[0]).ToArray());
        Assert.Equal("yesterday", blocks[1].QuerySelector(".cp-last")!.TextContent.Trim());
    }

    [Fact]
    public void WritingFromTheLongAbsentBlock_OpensANewConversation_WithThatPerson_ForThisStudio()
    {
        UseVisitsClock();
        var person = Guid.NewGuid();
        var cut = RenderFeed([Item(Client("Дарина", "Литвин") with { LinkedActorId = person }, new ClientVisitSummary(VisitsNow.AddDays(-80), VisitsNow.AddDays(-34), 9), ClientSegment.Gone)]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cp-write")));
        cut.Find(".cp-write").Click();

        cut.WaitForAssertion(() => Assert.EndsWith($"/me/messages/c/new?with={person}&as={TenantGuid}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
    }

    // The block is for the whole roster: a search narrows to ONE list, and a roster nobody has left has no block at all.
    [Fact]
    public void ThePhoneList_DrawsNoLongAbsentBlock_WhileSearching_OrWhenNobodyIsLongAbsent()
    {
        UseVisitsClock();
        var gone = Item(Client("Дарина", "Литвин"), new ClientVisitSummary(VisitsNow.AddDays(-80), VisitsNow.AddDays(-34), 9), ClientSegment.Gone);
        var searched = RenderFeed([gone, Item(Client("Анна", "Шевчук"), null, null)], query: "Дар");

        searched.WaitForAssertion(() => Assert.Single(searched.FindAll(".cp-block")));
        Assert.Empty(searched.FindAll(".cp-write, .cp-row--gone"));
    }

    // Phone marks: «А» for a membership (terracotta when it ends soon), «₴» for an awaited payment — each named for a screen reader, not by colour alone.
    [Fact]
    public void ThePhoneMarks_AreAMembershipAndAnAwaitedPayment_EachNamed()
    {
        UseVisitsClock();
        var cut = RenderFeed(
        [
            new ClientFeedItem(Client("Ірина", "Мороз") with { LinkedActorId = Guid.NewGuid() }, "Ірина Мороз", "Активний", Membership: new ClientMembershipSummary("Місяць", new DateOnly(2026, 11, 30), false)),
            new ClientFeedItem(Client("Тетяна", "Гнатюк") with { LinkedActorId = Guid.NewGuid() }, "Тетяна Гнатюк", "Активний", Membership: new ClientMembershipSummary("Місяць", new DateOnly(2026, 10, 25), true), Awaiting: new ClientAwaitingPayment(1, 25000)),
        ]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cp-row").Count));
        var rows = cut.FindAll(".cp-row");
        var irina = rows.Single(r => r.TextContent.Contains("Ірина"));
        var tetiana = rows.Single(r => r.TextContent.Contains("Тетяна"));

        Assert.Equal(["membership"], irina.QuerySelectorAll(".cp-mark").Select(m => m.GetAttribute("aria-label")!).ToArray());
        Assert.Empty(irina.QuerySelectorAll(".cp-mark--warn"));
        Assert.Equal(["membership ends soon", "awaiting payment"], tetiana.QuerySelectorAll(".cp-mark").Select(m => m.GetAttribute("aria-label")!).ToArray());
        Assert.Equal(2, tetiana.QuerySelectorAll(".cp-mark--warn").Length);
    }

    // The three numerals of the phone are the segments' axis: pressing one opens that segment (the table narrows), pressing the open one returns to the whole roster.
    [Fact]
    public void TheStats_AreThreeNumerals_AndPressingOneTogglesItsSegment()
    {
        var cut = RenderFeed(Client("Дарія", "Коваль"), query: null, segments: true);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cs-stat").Count));
        Assert.Equal(["cs-stat--walking", "cs-stat--new", "cs-stat--gone"], cut.FindAll(".cs-stat").Select(s => s.ClassList.Single(c => c.StartsWith("cs-stat--", StringComparison.Ordinal) && c != "cs-stat--active")).ToArray());
        Assert.Empty(cut.FindAll(".cs-stat--active"));   // the roster opens on «Усі» — no numeral is pressed (D52-X2)

        cut.FindAll(".cs-stat")[2].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cs-stat--active")));
        Assert.Contains("cs-stat--gone", cut.Find(".cs-stat--active").ClassList);

        cut.Find(".cs-stat--active").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cs-stat--active")));
    }

    private static ClientFeedItem Item(ClientDto client, ClientVisitSummary? visits, ClientSegment? segment) =>
        new(client, $"{client.FirstName} {client.LastName}", "Активний", Visits: visits, Segment: segment);

    // D39-S4: the row swipes to «Написати» — only for a person with an account.
    [Fact]
    public void APhoneRow_SwipesToWrite_OnlyForAPersonWithAnAccount()
    {
        var person = Guid.NewGuid();
        var cut = RenderFeed([Item(Client("Дарія", "Коваль") with { LinkedActorId = person }, null, null), Item(Client("Без", "Акаунта"), null, null)]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cp .fsr").Count));
        var key = Assert.Single(cut.FindAll(".cp .fsr-key"));
        key.Click();

        cut.WaitForAssertion(() => Assert.EndsWith($"/me/messages/c/new?with={person}&as={TenantGuid}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
    }

    // #5239 / #7450 slice 3 — the FlowPlate «Написати» key exists only for a client WITH an account (D24-K3) and takes the host to a new
    // conversation with THAT person, written for THIS studio. The manual send sheet it used to open is gone.
    [Fact]
    public void TappingWriteAction_OpensANewConversation_WithTheClientsAccount_ForThisStudio()
    {
        var person = Guid.NewGuid();
        var client = Client("Дарія", "Коваль") with { LinkedActorId = person };
        var cut = RenderFeed(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        cut.Find(".ct-row").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(dock.AllKeys(), k => k.IconName == "mail"));
        cut.InvokeAsync(() => dock.AllKeys().Single(k => k.IconName == "mail").OnClick.InvokeAsync());

        Assert.EndsWith($"/me/messages/c/new?with={person}&as={TenantGuid}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void AClientWithNoAccount_HasNoWriteKey_InvitingStandsInItsPlace_ThereIsNoFallbackChannel()
    {
        var client = Client("Дарія", "Коваль");
        var cut = RenderFeed(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        cut.Find(".ct-row").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(dock.AllKeys(), k => k.IconName == "send"));
        Assert.Contains("FlowOS", dock.AllKeys().Single(k => k.IconName == "send").Label);
        Assert.DoesNotContain("mail", dock.AllKeys().Select(k => k.IconName));
    }

    // #5245 — the same class of bug #5239 already fixed once for «Написати»: OnEnrolClick was declared as
    // a parameter on ClientDetail but never forwarded into the <CrmClientDetail> tag, so HasDelegate stayed
    // false and the fifth quick action rendered nothing for any client — caught live (a screenshot showed
    // four buttons, not five), not by any of EnrolSheet's own isolated tests, none of which render through
    // ClientDetail at all. This is the regression: the button must exist and open EnrolSheet with THIS
    // client locked in.
    [Fact]
    public void TappingEnrolAction_OpensEnrolSheet_WithClientPreset()
    {
        var client = Client("Дарія", "Коваль");
        Services.AddSingleton<ILearningPathClient>(new NoOpLearningPathClient());
        Services.AddSingleton<IEnrollmentClient>(new NoOpEnrollmentClient());
        var cut = RenderFeed(client);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ct-row")));
        cut.Find(".ct-row").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        TapPlateAction(cut, "Book", "Enrol");

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<EnrolSheet>()));
        var sheet = cut.FindComponent<EnrolSheet>();
        Assert.Equal(client, sheet.Instance.PresetClient);
        Assert.Contains($"{client.FirstName} {client.LastName}", cut.Markup, StringComparison.Ordinal);
    }

    // #5614 — the reported bug: open «Записати платіж» locked to one client (ClientDetail's own «Оплата»,
    // #4797), then click a DIFFERENT client's row in the master list still showing alongside it. OpenClient
    // set _selectedClient without calling ClearSelection() first — unlike every other generic-sheet opener
    // (OpenRecordFromClient/OpenSendFromClient/OpenWaitlistJoin) — so _recordOpen/_recordPresetClient stayed
    // true/set underneath the newly-opened ClientDetail: a half-filled payment form discarded with no
    // warning, and stale flags left for the next render to trip over.
    [Fact]
    public void ClickingAnotherClientRow_WhileRecordPaymentSheetOpen_ClosesTheSheetCleanly()
    {
        var clientA = Client("Дарія", "Коваль");
        var clientB = Client("Олена", "Шевченко");
        var cut = RenderFeed(clientA, clientB, Substitute.For<IHostPaymentClient>());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ct-row").Count));
        cut.FindAll(".ct-row")[0].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<ClientDetail>()));

        TapPlateAction(cut, "Payment", "Record");
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        // Whichever card the ring rendered first is the one now locked into the sheet — the rows are
        // ordered by the feed, not by declaration order, so identify the OTHER client instead of assuming
        // an index maps to clientA/clientB.
        var preset = cut.FindComponent<RecordPaymentSheet>().Instance.PresetClient;
        var other = Equals(preset, clientA) ? clientB : clientA;

        cut.FindAll(".ct-row")[1].Click();

        cut.WaitForAssertion(() =>
        {
            // Only the OTHER client's card — never both, and never the sheet surviving underneath it.
            Assert.Empty(cut.FindComponents<RecordPaymentSheet>());
            var detail = Assert.Single(cut.FindComponents<ClientDetail>());
            Assert.Equal(other.Id, detail.Instance.ClientId);
        });

        // The render tree alone can't tell the two cases apart — _selectedClient always wins the if/else
        // chain regardless of whatever _recordOpen is left holding underneath. The defect was the DANGLING
        // flag itself (a stale sheet ready to resurrect the moment something nulls _selectedClient without
        // going through the full ClearSelection(), e.g. BookingCancelled's own single-field
        // resets), so assert the field directly rather than a symptom the branch order already hides.
        var recordOpen = typeof(FeedPage).GetField("_recordOpen", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Assert.False((bool)recordOpen.GetValue(cut.FindComponent<FeedPage>().Instance)!);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        ClientDto clientA, ClientDto clientB, IHostPaymentClient paymentClient, string? query = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ClientsOnlyFeedStore([Item(clientA), Item(clientB)]));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<ICrmAdminClient>(_ => new FakeCrmAdminClient(clientA, clientB));
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);

        if (query is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?q={Uri.EscapeDataString(query)}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static ClientFeedItem Item(ClientDto client) =>
        new(client, $"{client.FirstName} {client.LastName}", "Активний");

    // #11449 — people of one last visit and one relationship start (an import stamps one instant on many clients) keep one place on the phone's list: the id last.
    [Fact]
    public void ThePhonesList_OfPeopleWhoTieOnVisitAndStart_IsOrderedByTheirId()
    {
        var start = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
        var visits = new ClientVisitSummary(start, start.AddDays(10), 3);
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).Order().ToArray();
        var items = ids.Select((id, rank) => new ClientFeedItem(
            Client($"T{rank}", "Імпорт") with { Id = id, RelationshipStartedAt = start }, $"T{rank}", "Активний", Visits: visits)).Reverse().ToList();

        var cut = Render<ClientsTable>(p => p.Add(c => c.Items, items));

        Assert.Equal(["T0", "T1", "T2", "T3"], cut.FindAll(".cp-name").Select(n => n.TextContent.Trim()));
    }

    private static ClientDto Client(string firstName, string lastName) => new(
        Guid.NewGuid(), firstName, lastName, $"{firstName}@example.com", null, "Active",
        GdprConsentGiven: true, IsErased: false, RelationshipStartedAt: DateTimeOffset.UtcNow.AddDays(-3));

    private sealed class ClientsOnlyFeedStore(IReadOnlyList<ClientFeedItem> items, bool segments = false) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ClientsId, "Feed.GroupClients", AllowsCreate: true, FeedRole.Clients,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]),
                SubViews: segments
                    ? [.. new[] { FeedGroupPolicy.ViewAll, FeedGroupPolicy.ViewWalking, FeedGroupPolicy.ViewNew, FeedGroupPolicy.ViewGone }.Select(view => new FeedGroup(
                        FeedGroupPolicy.ClientsId, "Feed.GroupClients", AllowsCreate: false, FeedRole.Clients,
                        (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]), ViewId: view))]
                    : null),
            // A second cell exists only so a test can switch away and back — the reload that used to
            // resurrect the deep-linked card (#2973).
            new FeedGroup(FeedGroupPolicy.SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
        ]);
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        private readonly IReadOnlyList<ClientDto> _clients;

        public FakeCrmAdminClient(params ClientDto[] clients) => _clients = clients;

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult(_clients);

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(_clients.FirstOrDefault(c => c.Id == clientId) ?? _clients[0]);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            var client = _clients.FirstOrDefault(c => c.Id == clientId) ?? _clients[0];
            return Task.FromResult<ClientCardModel?>(new ClientCardModel(
                client.Id, client.FirstName, client.LastName, client.Email, client.Phone, client.Status,
                IsErased: false, IsLinked: client.LinkedActorId is not null,
                IsEmailConfirmed: false, IsPhoneVerified: null, IsTelegramConnected: false,
                PrivateNote: null,
                TotalBookings: 0, ConfirmedBookings: 0, LastSeenAt: null,
                UsableMemberships: [], RecentActivity: []));
        }

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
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

    // #5245 — enough to let EnrolSheet mount inside the forwarding-regression test above; it never submits.
    private sealed class NoOpLearningPathClient : ILearningPathClient
    {
        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken ct)
            => Task.FromResult<PublishedLearningPathDto?>(null);

        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            PageRequest page, CancellationToken ct)
            => Task.FromResult(PagedResult<LearningPathListItemDto>.From([], 0, page));

        public Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            PageRequest page, CancellationToken ct)
            => Task.FromResult(PagedResult<LearningPathListItemDto>.From([], 0, page));

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(TenantId tenantId, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PublishedStepDto>?>([]);

        public Task<LearningPathDetailDto?> GetAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> RemoveStepAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ReorderStepsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> PublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> UnpublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ArchiveAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NoOpEnrollmentClient : IEnrollmentClient
    {
        public Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<EnrollmentProgressView> WithdrawAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<EnrollmentProgressView> MarkStepCompleteAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentView>>([]);
        public Task<EnrollmentProgressView> GetProgressAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }

    // D52-E3: the card has no «Ще», so these four actions have no key to tap; what is pinned is the HOST's wiring — the callback it hands the card opens its sheet for THIS client.
    private static void TapPlateAction(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string group, string action)
    {
        var detail = cut.FindComponent<ClientDetail>().Instance;
        var callback = action switch
        {
            "Enrol" => detail.OnEnrolClick,
            "Record" => detail.OnPaymentClick,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
        cut.InvokeAsync(() => callback.InvokeAsync());
    }
}
