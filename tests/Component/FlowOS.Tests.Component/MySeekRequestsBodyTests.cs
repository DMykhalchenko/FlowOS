// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #12147 «Мої запити» — boards MySeekRequests (the list) and MySeekRequestSheet (the sheet). Component tests render the English copy.
public sealed class MySeekRequestsBodyTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private readonly FakeClient _client = new();

    public MySeekRequestsBodyTests()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(true);
        var clock = new PinnedClock(Now);
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), clock));
        Services.AddSingleton<IMySeekRequestsClient>(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static MySeekRequestRow Row(
        MySeekRequestState state, string? discipline = "Hatha", string? teacher = null, DateTimeOffset? expires = null, DateTimeOffset? ended = null,
        SessionFormat format = SessionFormat.Group, string? place = "Простір Дихання", SeekLevel? level = SeekLevel.Beginner) =>
        new(Guid.NewGuid(), discipline, format, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null, place, level, teacher, state,
            expires ?? new DateTimeOffset(2027, 1, 3, 12, 0, 0, TimeSpan.Zero), ended);

    [Fact]
    public void TheList_SplitsLiveFromFinished_AndSaysEachAsTheBoardDoes()
    {
        _client.Rows =
        [
            Row(MySeekRequestState.Live),
            Row(MySeekRequestState.Ending, discipline: "Pilates", teacher: "Марія Б.", format: SessionFormat.Online, place: null),
            Row(MySeekRequestState.SessionAppeared, discipline: "Vinyasa"),
            Row(MySeekRequestState.Faded, discipline: "Yin", ended: new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero)),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Active2", "Finished2"], cut.FindAll(".msr-head").Select(h => h.TextContent).ToList());
            var rows = cut.FindAll("button.msr-row");
            Assert.Equal("Hatha · group", rows[0].QuerySelector(".msr-what")!.TextContent);
            Assert.Equal("until 3 January · Tue, Thu · evening · Простір Дихання", rows[0].QuerySelector(".msr-sub")!.TextContent);
            Assert.Equal("all|teachers", Side(rows[0]));
            Assert.Contains("until 3 January · Tue, Thu · evening · online", rows[1].QuerySelector(".msr-sub")!.TextContent);
            Assert.Equal("Марія Б.|ending", Side(rows[1]));
            Assert.NotNull(rows[1].QuerySelector(".msr-side-sub--rose"));
            Assert.Equal("Tue, Thu · evening · Простір Дихання", rows[2].QuerySelector(".msr-sub")!.TextContent);
            Assert.Equal("✓|a class appeared", Side(rows[2]));
            Assert.Equal("faded 2 November · Tue, Thu · evening · Простір Дихання", rows[3].QuerySelector(".msr-sub")!.TextContent);
            Assert.Contains("msr-row--done", rows[3].ClassName);
            Assert.DoesNotContain("msr-row--done", rows[0].ClassName);
            Assert.Contains("valid for 30 days", cut.Find(".msr-foot").TextContent);
        });
    }

    // D52-X102 (boards MySeekRequests, DeskMySeekRequests): the green key «Створити» at the head, to the general «Шукаю» form.
    [Fact]
    public void TheHead_HasTheCreateKey_ToTheGeneralSeekForm()
    {
        _client.Rows = [Row(MySeekRequestState.Live)];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var key = cut.Find(".msr-head-row a[href='" + SeekRoutes.GeneralPath + "']");
            Assert.Contains("Create", key.TextContent);
        });
    }

    // DeskMySeekRequests, DeskMySeekRequestsDone (#13038): from 1024 px the groups are tabs and each row is a line of a table.
    [Fact]
    public void TheWideScreen_HasTabsWithCounts_AndTheTableCells()
    {
        _client.Rows =
        [
            Row(MySeekRequestState.Live),
            Row(MySeekRequestState.Ending, teacher: "Марія Б."),
            Row(MySeekRequestState.SessionAppeared),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Active 2", "Finished 1"], cut.FindAll(".msr-tabs .seg-text").Select(t => t.TextContent).ToList());
            Assert.Equal(["true", "false"], cut.FindAll(".msr-tabs .seg-item").Select(t => t.GetAttribute("aria-checked")).ToList());
            Assert.Equal(["Request", "To", "Valid"], cut.FindAll(".msr-cols span").Select(c => c.TextContent).ToList());
            var rows = cut.FindAll("button.msr-row");
            Assert.Equal("Tue, Thu · evening · Простір Дихання", Cell(rows[0], "what"));
            Assert.Equal("until 3 January", Cell(rows[0], "until"));
            Assert.Equal("ending", Cell(rows[1], "until"));
            Assert.NotNull(rows[1].QuerySelector(".msr-until--rose"));
            Assert.Null(rows[0].Closest(".msr-group--off"));
            Assert.NotNull(rows[2].Closest(".msr-group--off"));
        });
    }

    [Fact]
    public void TheFinishedTab_IsAUrlPlace_AndDropsThePickedRequest()
    {
        var live = Row(MySeekRequestState.Live);
        _client.Rows = [live, Row(MySeekRequestState.Faded, ended: new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero))];
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/requests?request=" + live.Id);

        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.FindAll(".msr-tabs .seg-item")[1].Click());

        Assert.EndsWith("/me/requests?tab=done", nav.Uri);
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.FindAll(".msr-tabs .seg-item")[1].GetAttribute("aria-checked"));
            Assert.Equal("Status", cut.FindAll(".msr-cols span")[2].TextContent);
        });
    }

    [Fact]
    public void TheCard_SaysUntilWhenToWhomItIsAddressed()
    {
        var row = Row(MySeekRequestState.Ending) with { ToSpace = "Простір Дихання" };
        _client.Rows = [row];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Request · valid until 3 January", cut.Find(".msr-sheet-kicker").TextContent);
            Assert.Equal("addressed to the space “Простір Дихання” · ending", cut.Find("[data-line='addressed']").TextContent);
            Assert.Equal("Tospace", cut.Find(".msr-line.msr-wide").TextContent);
            Assert.Equal("true", cut.Find("button.msr-row").GetAttribute("aria-current"));
        });
    }

    private static string Cell(AngleSharp.Dom.IElement row, string cell) => row.QuerySelector($"[data-cell='{cell}']")!.TextContent;

    private FlowOS.Web.Components.ShellDockState Dock => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();

    private FlowOS.Web.Components.DockKey Key(string role) => Dock.Current!.Keys!.Single(k => k.Role == role);

    private static string Side(AngleSharp.Dom.IElement row) =>
        row.QuerySelector(".msr-side .msr-side-top")!.TextContent + "|" + row.QuerySelector(".msr-side .msr-side-sub")!.TextContent;

    [Fact]
    public void NoRequests_SaysSo_AndDrawsNoGroup()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("No requests yet", cut.Find("[data-state='empty']").TextContent));
        Assert.Empty(cut.FindAll(".msr-head"));
    }

    // MySeekRequestsAnswered (D52-X63v (2)): the request stays in «Діють» and a confirmed one carries the teacher's line.
    [Fact]
    public void AConfirmedLiveRow_CarriesTheTeachersLine_AnOtherRowDoesNot()
    {
        _client.Rows = [Row(MySeekRequestState.Live, teacher: "Марія Б.") with { TeacherConfirmed = true }, Row(MySeekRequestState.Live)];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("button.msr-row");
            Assert.Equal(2, rows.Count);
            Assert.Single(rows[0].QuerySelectorAll(".msr-sub--ok"));
            Assert.Empty(rows[1].QuerySelectorAll(".msr-sub--ok"));
            Assert.Equal("Active2", cut.Find(".msr-head").TextContent);
        });
    }

    [Fact]
    public void ARow_OpensItsSheetAsAUrlPlace()
    {
        var row = Row(MySeekRequestState.Live);
        _client.Rows = [row];

        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button.msr-row").Click());

        Assert.Contains("request=" + row.Id, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void TheSheetOfALiveRequest_SaysToWhomUntilWhen_WhenWhereLevel_AndOffersBothKeys()
    {
        var row = Row(MySeekRequestState.Live);
        _client.Rows = [row];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fsh-sheet.fsh-sheet--beside-list"));
            var sheet = cut.Find("[data-sheet='request']");
            Assert.Equal("Hatha · group", sheet.QuerySelector(".msr-sheet-title")!.TextContent);
            Assert.Equal("All teachers · valid until 3 January", sheet.QuerySelector(".msr-sheet-sub")!.TextContent);
            Assert.Equal(["WhenTue, Thu · evening", "WhereПростір Дихання", "LevelBeginner"], sheet.QuerySelectorAll(".msr-line:not(.msr-wide)").Select(l => l.TextContent).ToList());
            Assert.Empty(sheet.QuerySelectorAll("button"));
        });
        // D52-K1/K20: the two actions are keys of the sheet's dock — «Скасувати запит» first, the main key «Подовжити» on the right.
        var keys = Dock.Current!.Keys!;
        Assert.Equal(["Cancel request", "Extend by 30 days"], keys.Select(k => k.Label));
        Assert.Equal([FlowOS.Web.Components.DockKeyKind.Danger, FlowOS.Web.Components.DockKeyKind.Primary], keys.Select(k => k.Kind));
    }

    [Fact]
    public void ARequestToASpace_NamesTheSpace_NotEveryTeacher()
    {
        var row = Row(MySeekRequestState.Live) with { ToSpace = "Простір Дихання" };
        _client.Rows = [row];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("space|to", Side(cut.Find("button.msr-row"))));
        Assert.StartsWith("Простір Дихання · ", cut.Find(".msr-sheet-sub").TextContent);
    }

    [Fact]
    public void TheSheetOfAFinishedRequest_SaysHowItEnded_AndOffersNoKey()
    {
        var row = Row(MySeekRequestState.Faded, teacher: "Марія Б.", ended: new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero), level: null);
        _client.Rows = [row];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("Марія Б. · faded 2 November", cut.Find(".msr-sheet-sub").TextContent));
        Assert.Empty(cut.FindAll("[data-sheet='request'] button"));
        Assert.Null(Dock.Current);
        Assert.Equal(2, cut.FindAll(".msr-line:not(.msr-wide)").Count);
    }

    [Fact]
    public async Task Extend_RenewsAsThisPerson_AndTheSheetStaysOnItsNewDate()
    {
        var row = Row(MySeekRequestState.Live);
        _client.Rows = [row];
        _client.AfterAct = [row with { ExpiresAtUtc = new DateTimeOffset(2027, 1, 4, 12, 0, 0, TimeSpan.Zero) }];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(Dock.Current));
        await cut.InvokeAsync(() => Key("renew").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("All teachers · valid until 4 January", cut.Find(".msr-sheet-sub").TextContent));
        Assert.Equal([("renew", row.Id)], _client.Acts);
        Assert.Equal(_person, _client.ActedAs);
    }

    [Fact]
    public async Task Cancel_WithdrawsWithNoConfirmStep_AndClosesTheSheet()
    {
        var row = Row(MySeekRequestState.Live);
        _client.Rows = [row];
        _client.AfterAct = [];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(Dock.Current));
        await cut.InvokeAsync(() => Key("withdraw").OnClick.InvokeAsync());

        Assert.Equal([("withdraw", row.Id)], _client.Acts);
        Assert.DoesNotContain("request=", Services.GetRequiredService<NavigationManager>().Uri);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.msr-row")));
    }

    [Fact]
    public async Task AFailedAct_SaysSo_AndKeepsTheSheet()
    {
        var row = Row(MySeekRequestState.Live);
        _client.Rows = [row];
        _client.FailActs = true;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/requests?request=" + row.Id);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(Dock.Current));
        await cut.InvokeAsync(() => Key("renew").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("didn't work", cut.Find(".msr-error").TextContent));
        Assert.NotNull(cut.Find("[data-sheet='request']"));
    }

    [Fact]
    public void ThePage_WithTheSeekFlagOff_GoesToTheFeed_AndWithItOn_DrawsTheList()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/requests");
        Render<MySeekRequestsPage>();
        Assert.EndsWith("/me/feed", nav.Uri);
    }

    [Fact]
    public void ThePage_WithTheSeekFlagOn_DrawsTheList()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/requests");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<MySeekRequestsPage>());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".msr-title")));
        Assert.EndsWith("/me/requests", nav.Uri);
    }

    [Fact]
    public void ThePageRequiresASignedInPerson() =>
        Assert.NotEmpty(typeof(MySeekRequestsPage).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));

    private readonly Guid _personId = Guid.NewGuid();

    private PlatformActorId _person => new(_personId);

    private Task<AuthenticationState> AuthState() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.Name, "Student"),
        new Claim("platform_actor_id", _personId.ToString()),
    ], "test"))));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<MySeekRequestsBody>());

    private sealed class FakeClient : IMySeekRequestsClient
    {
        public IReadOnlyList<MySeekRequestRow> Rows { get; set; } = [];
        public IReadOnlyList<MySeekRequestRow>? AfterAct { get; set; }
        public bool FailActs { get; set; }
        public List<(string, Guid)> Acts { get; } = [];
        public PlatformActorId? ActedAs { get; private set; }

        public Task<IReadOnlyList<MySeekRequestRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken) => Task.FromResult(Rows);

        public Task RenewAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken) => Act("renew", student, requestId);

        public Task WithdrawAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken) => Act("withdraw", student, requestId);

        private Task Act(string what, PlatformActorId student, Guid id)
        {
            if (FailActs)
                throw new InvalidOperationException("relationships.interest_request_not_renewable");
            Acts.Add((what, id));
            ActedAs = student;
            if (AfterAct is { } after)
                Rows = after;
            return Task.CompletedTask;
        }
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
