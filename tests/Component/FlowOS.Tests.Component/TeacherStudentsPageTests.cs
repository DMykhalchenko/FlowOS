using NSubstitute;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.People;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TeacherStudentsPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static PersonRowDto Row(string name, int daysSince, int? daysSinceLastAct, int acts = 5, bool channelOpen = true) =>
        new(new PlatformActorId(Guid.NewGuid()), name, null, PersonRelation.Client, false, false, channelOpen,
            Now.AddDays(-daysSince), daysSinceLastAct is { } d ? Now.AddDays(-d) : null, acts, []);

    private int _failingReads;

    // #10732 (audit class К5) — a failed read is an error with a retry, never a bare paragraph; the retry shows the list once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryShowsTheList()
    {
        _failingReads = 1;
        var cut = RenderPage([Row("Marta", 90, 1)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.DoesNotContain("Marta", cut.Markup);

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Marta", cut.Markup));
    }

    [Fact]
    public void SegmentsAreCountedByTheOneThreshold_AndAPersonWhoNeverAttendedIsInNone()
    {
        var walking = Row("A", 90, 3);
        var fresh = Row("B", 10, 2);
        var gone = Row("C", 120, 60);
        var invited = Row("D", 5, null, acts: 0);

        Assert.Equal(ClientSegment.Walking, TeacherStudentSegments.Of(walking, Now));
        Assert.Equal(ClientSegment.New, TeacherStudentSegments.Of(fresh, Now));
        Assert.Equal(ClientSegment.Gone, TeacherStudentSegments.Of(gone, Now));
        Assert.Null(TeacherStudentSegments.Of(invited, Now));

        IReadOnlyList<PersonRowDto> all = [walking, fresh, gone, invited];
        Assert.Equal([walking], TeacherStudentSegments.Narrow(all, TeacherStudentSegments.Walking, Now));
        Assert.Equal(all, TeacherStudentSegments.Narrow(all, TeacherStudentSegments.All, Now));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IReadOnlyList<PersonRowDto> students, int followers = 0, IReadOnlyList<BookedPersonDto>? booked = null, IReadOnlyList<PersonRowDto>? followerRows = null, Guid? selected = null, IReadOnlyList<TeacherStudio>? studios = null)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Security.IClientPermissionCheck>());
        Services.AddScoped<FlowOS.Web.Components.ActiveFacetRoles>();
        Services.AddScoped<IPeopleClient>(_ => new FakePeople(students, followers) { FailingReads = _failingReads, Booked = booked ?? [], FollowerRows = followerRows ?? [], Studios = studios ?? [] });
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherStudentsPage>(c => c.Add(p => p.SelectedPersonId, selected)));
    }

    [Fact]
    public void ARowSaysWhereThePersonComesToTheTeacher_AndAClassThatCouldNotBeReadSaysNothing()
    {
        var cut = RenderPage([
            Row("In Studio", 90, 1) with { Source = PersonSource.Studio, PlaceName = "Тиша" },
            Row("Rented Hall", 90, 2) with { Source = PersonSource.Rental, PlaceName = "Поділ" },
            Row("Online One", 90, 3) with { Source = PersonSource.Online },
            Row("Own Place", 90, 4) with { Source = PersonSource.InPerson },
            Row("Unknown", 90, 5),
            Row("With Plan", 90, 6) with { Source = PersonSource.InPerson, Plan = new PlanProgress(3, 8) },
            Row("Plan Only", 90, 7) with { Plan = new PlanProgress(0, 4) }]);

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll("[data-testid=my-student-row]").Count));
        Assert.Equal(["Тиша · studio", "rental · Поділ", "online", "in person", "in person · plan 3 of 8", "plan 0 of 4"], cut.FindAll("[data-testid=my-student-source]").Select(t => t.TextContent));
    }

    // #13035, D27-T3 — a studio's student is a name and a count for the teacher: the row says the details are the studio's, not that the person withheld them.
    [Fact]
    public void AStudiosStudentWithNoTieOfTheirOwnSaysTheDetailsAreTheStudios()
    {
        var cut = RenderPage([
            Row("In Studio", 90, 1, channelOpen: false) with { Source = PersonSource.Studio, PlaceName = "Тиша" },
            Row("Also Mine", 90, 2) with { Source = PersonSource.Studio, PlaceName = "Тиша" }]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=my-student-row]").Count));
        Assert.Equal(["—", "not shared"], cut.FindAll(".ts-col-contact").Select(c => c.TextContent));
        Assert.Equal(["Тиша · studio · name only", "Тиша · studio"], cut.FindAll("[data-testid=my-student-source]").Select(t => t.TextContent));
        Assert.Equal("name only · details are with the studio", Assert.Single(cut.FindAll("[data-testid=my-student-name-only]")).TextContent);
    }

    [Fact]
    public void APersonWithNoNameAndNoOpenContactIsNotInTheList_AndTheCountsLeaveThemOut()
    {
        var cut = RenderPage([
            Row("Marta", 90, 1),
            Row("", 90, 2),
            Row("", 90, 3) with { ContactShared = true }]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=my-student-row]").Count));
        Assert.Contains("2", cut.Find(".ts-order-n").TextContent);
    }

    [Fact]
    public void TheInviteDoorIsInTheHeaderOnAWideScreen_AndTheDockLeavesItToThePageThere()
    {
        var cut = RenderPage([Row("Marta", 90, 1)]);

        cut.WaitForAssertion(() => Assert.Equal("/practitioner/students?add=true", cut.Find("[data-testid=my-students-invite-desk]").GetAttribute("href")));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Invite");
        Assert.True(dock.Current!.HiddenOnDesktop);
    }

    [Fact]
    public void ARowOpensTheCardOfThatStudent()
    {
        var student = Row("Marta", 90, 1);
        var cut = RenderPage([student]);

        cut.WaitForAssertion(() => Assert.Equal($"/practitioner/students/{student.ActorId.Value}", cut.Find("[data-testid=my-student-open]").GetAttribute("href")));
    }

    [Theory]
    [InlineData(SlotOwnerKind.Studio, true, ClassFormat.InPerson, PersonSource.Studio)]
    [InlineData(SlotOwnerKind.Practitioner, true, ClassFormat.InPerson, PersonSource.Rental)]
    [InlineData(SlotOwnerKind.Practitioner, false, ClassFormat.Online, PersonSource.Online)]
    [InlineData(SlotOwnerKind.Practitioner, false, ClassFormat.InPerson, PersonSource.InPerson)]
    [InlineData(SlotOwnerKind.Practitioner, false, ClassFormat.Hybrid, PersonSource.InPerson)]
    public void TheSourceIsDecidedByWhoOwnsTheClassAndWhereItIs(SlotOwnerKind owner, bool hasVenue, ClassFormat format, PersonSource expected) =>
        Assert.Equal(expected, PeopleClient.SourceOf(new SlotOrigin(owner, hasVenue ? Guid.NewGuid() : null, format)));

    [Fact]
    public void TheTwoFiltersNarrowTheList_AndPressingTheOpenOneReturnsToAll()
    {
        var cut = RenderPage([Row("Shared One", 90, 1) with { ContactShared = true }, Row("Owes One", 90, 2) with { AwaitingPayment = true }, Row("Plain One", 90, 3)]);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=my-student-row]").Count));
        cut.Find("[data-testid=my-students-flag-contact]").Click();
        Assert.Equal(["Shared One"], cut.FindAll(".ts-name").Select(n => n.TextContent));

        cut.Find("[data-testid=my-students-flag-awaiting]").Click();
        Assert.Equal(["Owes One"], cut.FindAll(".ts-name").Select(n => n.TextContent));

        cut.Find("[data-testid=my-students-flag-awaiting]").Click();
        Assert.Equal(3, cut.FindAll("[data-testid=my-student-row]").Count);
    }

    // #13593 (board DeskMyStudents) — «Пошук» narrows by name, «Де» by the place the column names; «Скинути» brings the list back.
    [Fact]
    public async Task SearchAndWhere_NarrowTheList()
    {
        var cut = RenderPage([
            Row("Marta", 90, 1) with { Source = PersonSource.Online },
            Row("Ivan", 90, 2) with { Source = PersonSource.InPerson },
            Row("Maria", 90, 3) with { Source = PersonSource.InPerson }]);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=my-student-row]").Count));

        var filter = cut.FindComponent<FlowFilter>();
        Assert.False(filter.Instance.PhoneRow);
        Assert.Equal(["all", "in person", "online"], filter.Instance.Categories.Single(c => c.Id == "where").Options.Select(o => o.Key));

        await cut.InvokeAsync(() => filter.Instance.OnChange.InvokeAsync(new FilterChange("where", ["in person"])));
        Assert.Equal(["Ivan", "Maria"], cut.FindAll(".ts-name").Select(n => n.TextContent));

        await cut.InvokeAsync(() => filter.Instance.OnChange.InvokeAsync(new FilterChange("q", ["mar"])));
        Assert.Equal(["Maria"], cut.FindAll(".ts-name").Select(n => n.TextContent));

        await cut.InvokeAsync(() => filter.Instance.OnReset.InvokeAsync());
        Assert.Equal(3, cut.FindAll("[data-testid=my-student-row]").Count);
    }

    [Fact]
    public void TheListIsNewestVisitFirst_AndPressingANumeralNarrowsIt()
    {
        var cut = RenderPage([Row("Old Gone", 120, 60), Row("Recent One", 90, 1), Row("Fresh Two", 10, 5)]);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=my-student-row]").Count));
        Assert.Equal(["Recent One", "Fresh Two", "Old Gone"], cut.FindAll(".ts-name").Select(n => n.TextContent));

        cut.Find(".cs-stat--gone").Click();

        Assert.Equal(["Old Gone"], cut.FindAll(".ts-name").Select(n => n.TextContent));
    }

    // #10116 (board DeskMyStudents) — the desktop head is one row of tabs: the segments and «Підписники» together; a segment belongs to the students, so pressing it leaves the followers.
    [Fact]
    public void TheDesktopRowHoldsTheSegmentsAndTheFollowers_AndASegmentLeavesTheFollowers()
    {
        var cut = RenderPage([Row("Old Gone", 120, 60), Row("Fresh Two", 10, 5)], followers: 2);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=my-student-row]").Count));
        var tabs = cut.FindAll("[data-testid=my-students-desk-tabs] [role=tab]");
        Assert.Equal(5, tabs.Count);
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));   // opens on «Усі» (D52-X2)

        tabs[4].Click();
        Assert.Equal("true", cut.FindAll("[data-testid=my-students-desk-tabs] [role=tab]")[4].GetAttribute("aria-selected"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-row]"));

        cut.FindAll("[data-testid=my-students-desk-tabs] [role=tab]")[3].Click();
        Assert.Equal("true", cut.FindAll("[data-testid=my-students-desk-tabs] [role=tab]")[3].GetAttribute("aria-selected"));
        Assert.Equal(["Old Gone"], cut.FindAll(".ts-name").Select(n => n.TextContent));
    }

    // #8762 (D15-W4, board Swipe) — «Написати» is a swipe key where the student has opened the channel, and it opens the new conversation with that person.
    [Fact]
    public void TheSwipeKeyWrites_OnlyToAStudentWhoseChannelIsOpen()
    {
        var open = Row("Open One", 90, 1);
        var closed = Row("Closed Two", 90, 2, channelOpen: false);
        var cut = RenderPage([open, closed]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=my-student-row]").Count));
        var keys = cut.FindAll("[data-testid=my-student-row] .fsr-key");
        Assert.Single(keys);
        Assert.Equal("Write", keys[0].TextContent);

        keys[0].Click();

        Assert.EndsWith($"/me/messages/c/new?with={open.ActorId.Value}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void WithNoStudents_ItShowsTheEmptyStateAndTheInviteDoor()
    {
        var cut = RenderPage([]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-students-empty]")));
        Assert.Equal("/practitioner/students?add=true", cut.Find("a.ts-invite").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-row]"));
    }

    // Board MyStudentsEmpty (#10116): the kicker stands above the title, the count is part of each tab, and the three ways are the page's own numbered column.
    // #13595 — board DeskMyStudents: the teacher's sections row, «Учні» current.
    [Fact]
    public void ThePage_DrawsTheTeacherSectionRow_WithStudentsCurrent()
    {
        var cut = RenderPage([]);

        cut.WaitForAssertion(() =>
        {
            var current = cut.Find("[data-testid=teacher-sections] a[aria-current=page]");
            Assert.Equal("/practitioner/students", current.GetAttribute("href"));
            Assert.Equal(
                ["/practitioner/overview", "/practitioner/students", "/me/feed?group=payments", "/settings?active=profile"],
                cut.FindAll("[data-testid=teacher-sections] a").Select(a => a.GetAttribute("href")));
        });
    }

    // #13594 — board DeskMyStudents, D27-T3: «У студіях» under the list, one row per studio that is not the teacher's own.
    [Fact]
    public void TheStudiosWhereTheTeacherLeads_StandUnderTheList()
    {
        var cut = RenderPage([Row("Дарина Руденко", 30, 2)], studios: [new TeacherStudio(Guid.NewGuid(), "Тиша", "tysha", 1)]);

        cut.WaitForAssertion(() =>
        {
            var studio = cut.Find("[data-testid=my-students-studio]");
            Assert.Equal("/s/tysha", studio.GetAttribute("href"));
            Assert.Contains("Тиша", studio.TextContent);
        });
    }

    [Fact]
    public void WithoutSuchAStudio_ThereIsNoBlock()
    {
        var cut = RenderPage([Row("Дарина Руденко", 30, 2)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-row]")));
        Assert.Empty(cut.FindAll("[data-testid=my-students-studios]"));
    }

    private static BookedPersonDto Booked(string name, Guid? actor = null) =>
        new(new PlatformActorId(actor ?? Guid.NewGuid()), name, null, Guid.NewGuid(), "Yin", Now.AddDays(2));

    // D52-X82 (board MyStudentsBooked, #12666): a person booked and not yet marked stands in their own section above the students, with the class and «Написати».
    [Fact]
    public void ABookedPersonStandsInTheBookedSection_WithTheClassAndAWriteLink()
    {
        var booked = Booked("Sofia Lys");
        var cut = RenderPage([Row("Marta", 90, 1)], booked: [booked]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=my-students-booked-row]")));
        var row = cut.Find("[data-testid=my-students-booked-row]");
        Assert.Contains("Sofia Lys", row.TextContent);
        Assert.Contains("Yin", cut.Find("[data-testid=my-students-booked-class]").TextContent);
        Assert.Equal($"/me/messages/c/new?with={booked.ActorId.Value}", cut.Find("[data-testid=my-students-booked-write]").GetAttribute("href"));
        Assert.Contains("Booked", cut.Find("[data-testid=my-students-booked-head]").TextContent);
        Assert.DoesNotContain("Sofia", string.Concat(cut.FindAll("[data-testid=my-student-row]").Select(r => r.TextContent)));
    }

    // Marked «був» means an attendance: the person is a student then and is not shown twice.
    [Fact]
    public void ABookedPersonWhoAlreadyAttended_IsNotInTheBookedSection()
    {
        var student = Row("Marta", 90, 1);
        var cut = RenderPage([student], booked: [Booked("Marta", student.ActorId.Value), Booked("Sofia Lys")]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=my-students-booked-row]")));
        Assert.Contains("Sofia Lys", cut.Find("[data-testid=my-students-booked-row]").TextContent);
    }

    [Fact]
    public void WithNoBookedPerson_ThereIsNoBookedSection()
    {
        var cut = RenderPage([Row("Marta", 90, 1)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-row]")));
        Assert.Empty(cut.FindAll("[data-testid=my-students-booked-head]"));
    }

    // A teacher with no student yet but a seat booked sees the section above the empty state, not instead of it.
    [Fact]
    public void WhenThereAreNoStudentsYet_TheBookedSectionStillShows()
    {
        var cut = RenderPage([], booked: [Booked("Sofia Lys")]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=my-students-booked-row]")));
        Assert.NotEmpty(cut.FindAll("[data-testid=my-students-empty]"));
    }

    [Fact]
    public void TheEmptyState_HasTheKickerAboveTheTitle_AndTheThreeWays()
    {
        var cut = RenderPage([]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("p.ts-kicker")));
        Assert.Equal("Teaching", cut.Find("p.ts-kicker").TextContent);
        Assert.Equal(3, cut.FindAll("ol.ts-ways > li").Count);
        Assert.Equal(2, cut.FindAll(".ts-tabs .fgb-tab").Count);
        Assert.All(cut.FindAll(".ts-tabs .fgb-tab"), tab => Assert.NotEmpty(tab.QuerySelectorAll(".fgb-count")));
    }

    // #13035, board DeskMyStudentFollower — a follower's row opens their card, and beside that card the list stands on «Followers» with the row marked.
    [Fact]
    public void AFollowersRowOpensTheirCard_AndBesideItTheListStandsOnFollowers()
    {
        var follower = Row("Maria", 5, null, acts: 0);
        var cut = RenderPage([Row("A", 90, 3)], followers: 1, followerRows: [follower], selected: follower.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal($"/practitioner/students/{follower.ActorId.Value}", cut.Find("[data-testid=my-follower-open]").GetAttribute("href")));
        Assert.Equal("true", cut.Find("[data-testid=my-follower-open]").GetAttribute("aria-current"));
    }

    private sealed class FakePeople(IReadOnlyList<PersonRowDto> students, int followers) : IPeopleClient
    {
        public IReadOnlyList<PersonRowDto> FollowerRows { get; set; } = [];

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public IReadOnlyList<BookedPersonDto> Booked { get; set; } = [];

        public IReadOnlyList<TeacherStudio> Studios { get; set; } = [];

        public Task<IReadOnlyList<TeacherStudio>> GetTeacherStudiosAsync(PlatformActorId teacherId, IReadOnlyCollection<TenantId> ownSpaces, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Studios);

        public Task<IReadOnlyList<BookedPersonDto>> GetTeacherBookedAsync(PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Booked);

        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken) =>
            FailingReads > 0 && FailingReads-- > 0 ? throw new InvalidOperationException("read failed") : Task.FromResult(query.Relation == PeopleRelationFilter.Followers
                ? new PeoplePageDto(FollowerRows, FollowerRows.Count, new PeopleCountsDto(students.Count, 0, followers, 0, 0))
                : new PeoplePageDto(students, students.Count, new PeopleCountsDto(students.Count, 0, followers, 0, 0)));

        public Task<PeoplePageDto> GetStudentPeopleAsync(PlatformActorId studentId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteStudentActionAsync(PlatformActorId studentId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StudentNextClass?> GetTeacherStudentNextClassAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult<StudentNextClass?>(null);

        public Task<IReadOnlyList<PlanChoice>> GetTeacherPlanChoicesAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PlanChoice>>([]);

        public Task EnrolTeacherStudentIntoPlanAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid learningPathId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> GetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task SetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, string? note, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> GetTeacherStudentPhoneAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);


        public Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
