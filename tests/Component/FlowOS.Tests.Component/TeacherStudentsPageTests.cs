using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.CRM;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.People;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TeacherStudentsPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static PersonRowDto Row(string name, int daysSince, int? daysSinceLastAct, int acts = 5) =>
        new(new PlatformActorId(Guid.NewGuid()), name, null, PersonRelation.Client, false, false, true,
            Now.AddDays(-daysSince), daysSinceLastAct is { } d ? Now.AddDays(-d) : null, acts, []);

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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IReadOnlyList<PersonRowDto> students, int followers = 0)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddScoped<IPeopleClient>(_ => new FakePeople(students, followers));
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherStudentsPage>());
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

    [Fact]
    public void WithNoStudents_ItShowsTheEmptyStateAndTheInviteDoor()
    {
        var cut = RenderPage([]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-students-empty]")));
        Assert.Equal("/practitioner/students/invite", cut.Find("a.ts-invite").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-row]"));
    }

    private sealed class FakePeople(IReadOnlyList<PersonRowDto> students, int followers) : IPeopleClient
    {
        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(query.Relation == PeopleRelationFilter.Followers
                ? new PeoplePageDto([], 0, new PeopleCountsDto(students.Count, 0, followers, 0, 0))
                : new PeoplePageDto(students, students.Count, new PeopleCountsDto(students.Count, 0, followers, 0, 0)));

        public Task<PeoplePageDto> GetStudentPeopleAsync(PlatformActorId studentId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteStudentActionAsync(PlatformActorId studentId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
