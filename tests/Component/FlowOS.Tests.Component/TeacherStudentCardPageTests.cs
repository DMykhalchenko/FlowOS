using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components;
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
            Now.AddDays(-200), Now.AddDays(-1), acts, [PersonAction.Hide], Source: PersonSource.InPerson, ContactShared: true);

    private FakePeople _people = default!;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCard(IReadOnlyList<PersonRowDto> students, Guid personId, string? phone = null, StudentNextClass? next = null, string? note = null, IReadOnlyList<PlanChoice>? choices = null)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddScoped<IPeopleClient>(_ => _people = new FakePeople(students, phone, next, note, choices ?? []));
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
    public void ADisclosedPhoneGivesACallDoor()
    {
        var shared = Row(channelOpen: true) with { ContactShared = true };
        var withPhone = RenderCard([shared], shared.ActorId.Value, "+380671231245");
        withPhone.WaitForAssertion(() => Assert.Equal("tel:+380671231245", withPhone.Find("[data-testid=my-student-card-call]").GetAttribute("href")));
    }

    [Fact]
    public void ThePlanLineNamesThePlanAndTheProgress_AndIsAbsentWithoutAPlan()
    {
        var student = Row(channelOpen: true) with { Plan = new PlanProgress(4, 8, "Основи віньяси") };
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal("Основи віньяси · plan 4 of 8", cut.Find("[data-testid=my-student-card-plan] .tc-line-v").TextContent));
    }

    [Fact]
    public void TheNextLineGivesTheTimeAndTheTitle_AndIsAbsentWithoutAClass()
    {
        var student = Row(channelOpen: true);
        var withNext = RenderCard([student], student.ActorId.Value, next: new StudentNextClass(Now.AddDays(2), "Вечірня віньяса"));
        withNext.WaitForAssertion(() => Assert.EndsWith(" · Вечірня віньяса", withNext.Find("[data-testid=my-student-card-next] .tc-line-v").TextContent));
    }

    [Fact]
    public void WithoutAClassThereIsNoNextLine()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-next]"));
    }

    [Fact]
    public void TheNoteShowsWhatWasSaved_AndLeavingTheFieldSavesIt()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value, note: "Любить ранкові заняття.");

        cut.WaitForAssertion(() => Assert.Equal("Любить ранкові заняття.", cut.Find("[data-testid=my-student-card-note]").GetAttribute("value")));
        cut.Find("[data-testid=my-student-card-note]").Change("Місце біля вікна");

        Assert.Equal("Місце біля вікна", _people.SavedNote);
    }

    [Fact]
    public void ThePlanRowOpensThePickerWithThePlans_AndThePlanTheyAreOnIsMutedWithItsReason()
    {
        var student = Row(channelOpen: true);
        var on = new PlanChoice(Guid.NewGuid(), "Основи віньяси", 8, AlreadyOn: true);
        var open = new PlanChoice(Guid.NewGuid(), "Ранкова практика", 5, AlreadyOn: false);
        var cut = RenderCard([student], student.ActorId.Value, choices: [on, open]);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));
        cut.Find("[data-testid=my-student-card-enrol]").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=enrol-plan-option]")));
        Assert.Contains("Основи віньяси", cut.Find("[data-testid=enrol-plan-off]").TextContent);
        Assert.Contains("already on this plan", cut.Find("[data-testid=enrol-plan-off]").TextContent);
    }

    [Fact]
    public void PickingAPlanEnrolsAtOnce_AndTheSheetCloses()
    {
        var student = Row(channelOpen: true);
        var plan = new PlanChoice(Guid.NewGuid(), "Ранкова практика", 5, AlreadyOn: false);
        var cut = RenderCard([student], student.ActorId.Value, choices: [plan]);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));
        cut.Find("[data-testid=my-student-card-enrol]").Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=enrol-plan-option]"));
        cut.Find("[data-testid=enrol-plan-option]").Click();

        Assert.Equal(plan.PathId, _people.EnrolledInto);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=enrol-plan-option]")));
    }

    [Fact]
    public void WithoutPublishedPlansThePickerOffersToCreateOne()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));
        cut.Find("[data-testid=my-student-card-enrol]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=enrol-plan-empty]")));
    }

    private void PressMore(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "More"));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "More").OnClick.InvokeAsync());
    }

    [Fact]
    public void MoreOffersTheOneRareAction_AndRemovingTakesAConfirmationStep()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        PressMore(cut);
        cut.WaitForAssertion(() => cut.Find("[data-testid=student-more-remove]"));
        Assert.Null(_people.Executed);

        cut.Find("[data-testid=student-more-remove]").Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=student-more-confirm]"));
        Assert.Null(_people.Executed);

        cut.Find("[data-testid=student-more-confirm]").Click();
        Assert.Equal(PersonAction.Hide, _people.Executed);
    }

    [Fact]
    public void AHiddenPersonIsNotInTheList_SoTheirCardIsNotShown()
    {
        var hidden = Row(channelOpen: true) with { IsHidden = true };
        var cut = RenderCard([hidden], hidden.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-missing]")));
    }

    [Fact]
    public void WithoutAPlanThereIsNoPlanLine()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-plan]"));
    }

    [Fact]
    public void WithoutADisclosedPhoneThereIsNoCallDoor()
    {
        var closed = Row(channelOpen: true);
        var without = RenderCard([closed], closed.ActorId.Value);
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(without.FindAll("[data-testid=my-student-card-call]"));
    }

    [Fact]
    public void ANamelessPersonWithNoOpenContactHasNoCard()
    {
        var nameless = Row(true) with { DisplayName = "", ContactShared = false };
        var cut = RenderCard([nameless], nameless.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-missing]")));
    }

    private sealed class FakePeople(IReadOnlyList<PersonRowDto> students, string? phone, StudentNextClass? next, string? note, IReadOnlyList<PlanChoice> choices) : IPeopleClient
    {
        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(new PeoplePageDto(students, students.Count, new PeopleCountsDto(students.Count, 0, 0, 0, 0)));

        public Task<StudentNextClass?> GetTeacherStudentNextClassAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(next);

        public string? SavedNote { get; private set; }

        public Guid? EnrolledInto { get; private set; }

        public Task<IReadOnlyList<PlanChoice>> GetTeacherPlanChoicesAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult(choices);

        public Task EnrolTeacherStudentIntoPlanAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid learningPathId, CancellationToken cancellationToken)
        {
            EnrolledInto = learningPathId;
            return Task.CompletedTask;
        }

        public Task<string?> GetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult(note);

        public Task SetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, string? value, CancellationToken cancellationToken)
        {
            SavedNote = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetTeacherStudentPhoneAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult(phone);

        public Task<PeoplePageDto> GetStudentPeopleAsync(PlatformActorId studentId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public PersonAction? Executed { get; private set; }

        public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken)
        {
            Executed = action;
            return Task.CompletedTask;
        }

        public Task ExecuteStudentActionAsync(PlatformActorId studentId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
