using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.People;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TeacherStudentCardPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static PersonRowDto Row(bool channelOpen, int acts = 24) =>
        new(new PlatformActorId(Guid.NewGuid()), "Olena Koval", null, PersonRelation.Client, false, false, channelOpen,
            Now.AddDays(-200), Now.AddDays(-1), acts, [], Source: PersonSource.InPerson, ContactShared: true);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCard(IReadOnlyList<PersonRowDto> students, Guid personId)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddScoped<IPeopleClient>(_ => new FakePeople(students));
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherStudentCardPage>(c => c.Add(p => p.PersonId, personId)));
    }

    [Fact]
    public void TheCardNamesTheStudent_TheVisitsAndTheWayToWrite()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student, Row(true)], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal("Olena Koval", cut.Find("[data-testid=my-student-card-name]").TextContent));
        Assert.Contains("24", cut.Find("[data-testid=my-student-card-visits]").TextContent);
        Assert.Equal($"/me/messages/c/new?with={student.ActorId.Value}", cut.Find("[data-testid=my-student-card-write]").GetAttribute("href"));
    }

    [Fact]
    public void WithoutAnOpenChannelThereIsNoWriteDoor()
    {
        var student = Row(channelOpen: false);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-write]"));
    }

    [Fact]
    public void APersonWhoIsNotInTheTeachersListIsNotShown()
    {
        var cut = RenderCard([Row(true)], Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-missing]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-name]"));
    }

    [Fact]
    public void ANamelessPersonWithNoOpenContactHasNoCard()
    {
        var nameless = Row(true) with { DisplayName = "", ContactShared = false };
        var cut = RenderCard([nameless], nameless.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-missing]")));
    }

    private sealed class FakePeople(IReadOnlyList<PersonRowDto> students) : IPeopleClient
    {
        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(new PeoplePageDto(students, students.Count, new PeopleCountsDto(students.Count, 0, 0, 0, 0)));

        public Task<PeoplePageDto> GetStudentPeopleAsync(PlatformActorId studentId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteStudentActionAsync(PlatformActorId studentId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
