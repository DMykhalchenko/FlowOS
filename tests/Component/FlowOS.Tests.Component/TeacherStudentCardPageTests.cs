using NSubstitute;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;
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

    private int _failingReads;
    private IReadOnlyList<PersonRowDto> _followers = [];

    private static PersonRowDto Follower(bool channelOpen = false) =>
        new(new PlatformActorId(Guid.NewGuid()), "Maria Bondar", null, PersonRelation.Follower, false, false, channelOpen,
            null, null, 0, [PersonAction.BlockFollower]);
    private FakePeople _people = default!;
    private FakeInvites _invites = default!;
    private FakeSales _sales = new([]);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCard(IReadOnlyList<PersonRowDto> students, Guid personId, string? phone = null, StudentNextClass? next = null, string? note = null, IReadOnlyList<PlanChoice>? choices = null, IReadOnlyList<InvitableClass>? classes = null, IReadOnlyList<OpenInvitationView>? invited = null, StudentLastPayment? paid = null)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddScoped<ITeacherInvitationClient>(_ => _invites = new FakeInvites(classes ?? [], invited ?? []));
        Services.AddScoped<FlowOS.Web.Memberships.ITeacherMembershipPlansClient>(_ => _sales);
        Services.AddSingleton(Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Security.IClientPermissionCheck>());
        Services.AddScoped<FlowOS.Web.Components.ActiveFacetRoles>();
        Services.AddScoped<IPeopleClient>(_ => _people = new FakePeople(students, phone, next, note, choices ?? []) { LastPayment = paid, FailingReads = _failingReads, Followers = _followers });
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherStudentCardPage>(c => c.Add(p => p.PersonId, personId)));
    }

    // #10732 (audit class К5) — a failed read is an error with a retry, never a bare paragraph; the retry shows the card once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryShowsTheCard()
    {
        _failingReads = 1;
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-name]"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Equal("Olena Koval", cut.Find("[data-testid=my-student-card-name]").TextContent));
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

    // #13592, boards MyStudentCard / MyStudentVisits: the row is a key; the sheet lists the classes by month with how each went, and a row opens its class.
    [Fact]
    public void TheVisitsRowOpensTheSheet_AndARowThereOpensItsClass()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);
        var slot = Guid.NewGuid();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-visits]")));
        _people.Visits = [new(slot, Now.AddDays(-1), "Evening flow", "Bright hall", false, StudentVisitOutcome.Came), new(Guid.NewGuid(), Now.AddDays(-40), "Morning flow", null, true, StudentVisitOutcome.Missed)];
        Assert.Empty(cut.FindAll("[data-testid=student-visit]"));

        cut.Find("button[data-testid=my-student-card-visits]").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=student-visit]").Count));
        var first = cut.FindAll("[data-testid=student-visit]")[0];
        Assert.Equal($"/me/event/{slot}", first.GetAttribute("href"));
        Assert.Contains("Evening flow · Bright hall", first.TextContent);
        Assert.Contains("came", first.TextContent);
        Assert.Contains("missed", cut.FindAll("[data-testid=student-visit]")[1].TextContent);
        Assert.Contains("24", cut.Find("[data-testid=student-visits-sub]").TextContent);
    }

    [Fact]
    public void WithoutAnOpenChannelThereIsNoWriteDoor()
    {
        var student = Row(channelOpen: false);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-write]"));
    }

    // #13035 — from 768 px the dock gives way to the foot of the panel, so the card draws it: without it «Ще · Записати» floated under the list.
    [Fact]
    public void TheCardsKeysStandAtTheFootOfItsPanel()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".tc > .fpa .fpa-key").Count));
    }

    // #13035, board MyStudentFollower — a follower is not a student: the name, why they are listed, and nothing of a student's record.
    [Fact]
    public void AFollowersCardNamesThemAndWhyTheyAreListed_AndNothingOfAStudent()
    {
        var follower = Follower();
        _followers = [follower];
        var cut = RenderCard([Row(true)], follower.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal("Maria Bondar", cut.Find("[data-testid=my-student-card-name]").TextContent));
        Assert.Contains("Keeps your page in favorites", cut.Find("[data-testid=my-student-card-from]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-write]"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-note]"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-visits]"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-enrol]"));
    }

    [Fact]
    public void AFollowerWithAnOpenChannelCanBeWrittenTo()
    {
        var follower = Follower(channelOpen: true);
        _followers = [follower];
        var cut = RenderCard([], follower.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal($"/me/messages/c/new?with={follower.ActorId.Value}", cut.Find("[data-testid=my-student-card-write]").GetAttribute("href")));
    }

    // Boards MyStudentFollowerMore → MyStudentFollowerBlock: «Ще», then the block is named and confirmed.
    [Fact]
    public void AFollowerIsBlockedFromTheMoreSheetAfterAConfirmation()
    {
        var follower = Follower();
        _followers = [follower];
        var cut = RenderCard([], follower.ActorId.Value);

        // The panel's foot draws «Ще» alone: «Назад» is the page's own back, and a follower is not invited to a class.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc > .fpa .fpa-key")));
        cut.Find(".tc > .fpa .fpa-key").Click();
        cut.WaitForAssertion(() => Assert.Equal("Block this person", cut.Find("[data-testid=student-more-remove]").TextContent));
        cut.Find("[data-testid=student-more-remove]").Click();
        Assert.Null(_people.Executed);
        cut.Find("[data-testid=student-more-confirm]").Click();

        cut.WaitForAssertion(() => Assert.Equal(PersonAction.BlockFollower, _people.Executed));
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

    // #13873, boards MyStudentCard and DeskMyStudents: «Наступне», «Навчання» and «Оплати вам» open the class, the plan and the payments of the person.
    [Fact]
    public void TheRowsWithAnArrow_OpenTheClassThePlanAndThePaymentsOfThePerson()
    {
        var (slot, plan) = (Guid.NewGuid(), Guid.NewGuid());
        var student = Row(channelOpen: true) with { Plan = new PlanProgress(4, 8, "Основи віньяси", plan) };
        var cut = RenderCard([student], student.ActorId.Value, next: new StudentNextClass(Now.AddDays(2), "Вечірня віньяса", slot), paid: new StudentLastPayment(25_000, Now.AddDays(-3)));

        cut.WaitForAssertion(() => Assert.Equal($"/me/event/{slot}", cut.Find("[data-testid=my-student-card-next]").GetAttribute("href")));
        Assert.Equal($"/practitioner/learning-paths/{plan}", cut.Find("[data-testid=my-student-card-plan]").GetAttribute("href"));
        Assert.Equal($"/me/feed?group=payments&payer={student.ActorId.Value}", cut.Find("[data-testid=my-student-card-paid]").GetAttribute("href"));
        Assert.All(["next", "plan", "paid"], row => Assert.NotNull(cut.Find($"[data-testid=my-student-card-{row}] svg")));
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

    // #12528, board MyStudentCardPlans (D52-J): «Записати на план · N опубліковані» counts the teacher's published plans, and «Скласти особистий план»
    // opens the new plan with this student set as its one student.
    private sealed class TwoPublished : FlowOS.Web.LearningPaths.IPlanStartClient
    {
        public Task<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>> GetPlansAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>>([Plan("a"), Plan("b")]);

        public Task<Guid> StartAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private static FlowOS.Web.LearningPaths.PublicPlanView Plan(string slug) =>
            new(Guid.NewGuid(), slug, slug, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Steps, null, null, 0, null, 0, []);
    }

    [Fact]
    public void ThePlanRows_CountThePublishedPlans_AndOfferAPersonalPlanForThisStudent()
    {
        Services.AddSingleton<FlowOS.Web.LearningPaths.IPlanStartClient>(new TwoPublished());
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Equal(" · 2 published", cut.Find("[data-testid=my-student-card-enrol-count]").TextContent));
        Assert.Equal($"/practitioner/learning-paths/new?student={student.ActorId.Value}",
            cut.Find("[data-testid=my-student-card-personal-plan]").GetAttribute("href"));
    }

    [Fact]
    public void NoPublishedPlan_NoCount()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-personal-plan]"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-enrol-count]"));
    }

    private static FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto SalePlan(string name, long kopecks, bool active = true) =>
        new(Guid.NewGuid(), name, 4, false, 30, kopecks, active, FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Group);

    private void WithTeacherSales(bool on) =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(on ? [FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.MembershipsTeacherSales] : []));

    // #12666 (board MyStudentCard, DEC-417): «Продати абонемент» is offered while the teacher has an abonement on sale, and only with Release.Memberships.TeacherSales.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void TheSellRow_IsThereOnlyWithAnAbonementOnSale_AndTheFlag(bool flagOn, bool onSale, bool shown)
    {
        WithTeacherSales(flagOn);
        _sales = new FakeSales([SalePlan("Базовий", 80000, active: onSale)]);
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));   // the positive half: the card is drawn
        Assert.Equal(shown, cut.FindAll("[data-testid=my-student-card-sell]").Count == 1);
    }

    // Board MyStudentCard (DEC-417, #12666): «Абонемент» — the teacher's own abonement the next visit is drawn from and its visits left; one that is
    // used up or ended, or any with the flag off, draws no row.
    [Theory]
    [InlineData(true, 2, "Пакет 4 · 2 left")]
    [InlineData(true, 0, null)]
    [InlineData(false, 2, null)]
    public void TheAbonementRow_ShowsTheTeachersAbonementWithTheVisitsLeft(bool flagOn, int left, string? shown)
    {
        WithTeacherSales(flagOn);
        var student = Row(channelOpen: true);
        _sales = new FakeSales([]) { Held = [Held(student.ActorId.Value, "Пакет 4", left)] };
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));   // the positive half: the card is drawn
        var rows = cut.FindAll("[data-testid=my-student-card-abonement] .tc-line-v");
        if (shown is null)
            Assert.Empty(rows);
        else
            Assert.Equal(shown, Assert.Single(rows).TextContent);
    }

    // #13873, board MyStudentAbonement: the row is a key; the sheet says what is left of how many, what it covers, the dates, the classes it was spent on and the sale, with a way to this student's payments.
    [Fact]
    public void TheAbonementRowOpensTheSheet_WithWhatIsLeft_TheClassesAndTheSale()
    {
        WithTeacherSales(true);
        var student = Row(channelOpen: true);
        var held = Held(student.ActorId.Value, "Пакет 4", 2);
        _sales = new FakeSales([])
        {
            Held = [held],
            Detail = new(9, [.. Enumerable.Range(0, 4).Select(i => new FlowOS.Web.Memberships.MembershipVisitView(Now.AddDays(-i), $"Flow {i}"))], new(Now.AddDays(-9), 80000)),
        };
        var cut = RenderCard([student], student.ActorId.Value);
        cut.WaitForAssertion(() => cut.Find("button[data-testid=my-student-card-abonement]"));
        Assert.Empty(cut.FindAll("[data-testid=student-abonement-sub]"));

        cut.Find("button[data-testid=my-student-card-abonement]").Click();

        cut.WaitForAssertion(() => Assert.Contains("9", cut.Find("[data-testid=student-abonement-of]").TextContent));
        Assert.Equal((student.ActorId, held.Id), _sales.Asked);
        Assert.Contains("Olena Koval", cut.Find("[data-testid=student-abonement-sub]").TextContent);
        Assert.Equal("2", cut.Find("[data-testid=student-abonement-left]").TextContent);
        Assert.Equal(3, cut.FindAll("[data-testid=student-abonement-visits] .sas-visit").Count);
        cut.Find("[data-testid=student-abonement-visits] button").Click();
        Assert.Equal(4, cut.FindAll("[data-testid=student-abonement-visits] .sas-visit").Count);
        var sale = cut.Find("[data-testid=student-abonement-sale]");
        Assert.Contains("800", sale.TextContent);
        Assert.EndsWith($"&payer={student.ActorId.Value}", sale.QuerySelector("a")!.GetAttribute("href"));
    }

    // A gift has no sale, and an unspent abonement no classes: the sheet says neither, and stands on what the card knows.
    [Fact]
    public void TheAbonementSheet_SaysNothingOfASaleOrClassesThatAreNotThere()
    {
        WithTeacherSales(true);
        var student = Row(channelOpen: true);
        _sales = new FakeSales([]) { Held = [Held(student.ActorId.Value, "Подарунок", 4)], Detail = new(4, [], null) };
        var cut = RenderCard([student], student.ActorId.Value);
        cut.WaitForAssertion(() => cut.Find("button[data-testid=my-student-card-abonement]"));

        cut.Find("button[data-testid=my-student-card-abonement]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find("[data-testid=student-abonement-term]").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=student-abonement-visits]"));
        Assert.Empty(cut.FindAll("[data-testid=student-abonement-sale]"));
        Assert.Empty(cut.FindAll("[data-testid=student-abonement-error]"));
    }

    private static FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto Held(Guid student, string plan, int left) =>
        new(Guid.NewGuid(), student, plan, left, false, "Active",
            new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero),
            FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Group);

    // Board TeacherSellNoPay (owner 11.12, «без ордера, варіант c»): the abonements on sale with the first chosen, «Початок» today, and «Продати» records the sale for the chosen one.
    [Fact]
    public void TheSellSheet_SellsTheChosenAbonementFromToday_AndCloses()
    {
        WithTeacherSales(true);
        var basic = SalePlan("Базовий", 80000);
        var standard = SalePlan("Стандарт", 140000);
        _sales = new FakeSales([basic, standard, SalePlan("Знятий", 50000, active: false)]);
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-sell]"));
        cut.Find("[data-testid=my-student-card-sell]").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=teacher-sell-plan]").Count));   // a withdrawn one is not offered
        Assert.Equal("true", cut.FindAll("[data-testid=teacher-sell-plan]")[0].GetAttribute("aria-checked"));
        Assert.Equal("Olena Koval", cut.Find("[data-testid=teacher-sell-student]").TextContent);
        Assert.Equal("/settings?active=teacher-payments", cut.Find("[data-testid=teacher-sell-connect]").GetAttribute("href"));
        cut.FindAll("[data-testid=teacher-sell-plan]")[1].Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Sell"));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Sell").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=teacher-sell-plan]")));
        var sold = Assert.Single(_sales.Sold);
        Assert.Equal(standard.Id, sold.PlanId);
        Assert.Equal(student.ActorId, sold.Student);
        Assert.Equal(DateOnly.FromDateTime(Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().Today), sold.FirstDay);
    }

    // A refusal keeps the sheet open with the failure, and nothing is recorded as sold.
    [Fact]
    public void AFailedSale_KeepsTheSheetOpenWithTheFailure()
    {
        WithTeacherSales(true);
        _sales = new FakeSales([SalePlan("Базовий", 80000)]) { Fails = true };
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-sell]"));
        cut.Find("[data-testid=my-student-card-sell]").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Sell"));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Sell").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => cut.Find("[data-testid=teacher-sell-error]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-sell-plan]"));
        Assert.Empty(_sales.Sold);
    }

    private sealed class FakeSales(IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto> plans) : FlowOS.Web.Memberships.ITeacherMembershipPlansClient
    {
        public List<(Guid PlanId, PlatformActorId Student, DateOnly FirstDay)> Sold { get; } = [];

        public bool Fails { get; init; }

        public IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto> Held { get; init; } = [];

        public FlowOS.Web.Memberships.SoldAbonementDetail? Detail { get; init; }

        public (PlatformActorId Student, Guid Id)? Asked { get; private set; }

        public Task<FlowOS.Web.Memberships.SoldAbonementDetail?> GetSoldDetailAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid membershipId, CancellationToken cancellationToken)
        {
            Asked = (studentId, membershipId);
            return Task.FromResult(Detail);
        }

        public Task<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto>> GetSoldToAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) =>
            Task.FromResult(Held);

        public Task<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken) => Task.FromResult(plans);

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto> CreateAsync(PlatformActorId teacherId, FlowOS.Web.Memberships.TeacherPlanInput input, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto> UpdateAsync(PlatformActorId teacherId, Guid planId, FlowOS.Web.Memberships.TeacherPlanInput input, bool isActive, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipSaleDto> SellAsync(PlatformActorId teacherId, Guid planId, PlatformActorId studentId, DateOnly firstDay, CancellationToken cancellationToken)
        {
            if (Fails)
                throw new InvalidOperationException("sale failed");
            Sold.Add((planId, studentId, firstDay));
            return Task.FromResult(new FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipSaleDto(Guid.NewGuid(), studentId.Value, "x", 4, false, 30, 80000, firstDay,
                FlowOS.Modules.Memberships.Domain.ValueObjects.TeacherMembershipSaleStatus.AwaitingPayment, null, DateTimeOffset.MinValue, null));
        }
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

    // #12528 staging walk: a refusal the domain names shows its own sentence, not «an unexpected error», and the sheet stays open.
    [Fact]
    public void ARefusedEnrolment_ShowsTheDomainsOwnSentence()
    {
        var student = Row(channelOpen: false);
        var plan = new PlanChoice(Guid.NewGuid(), "Ранкова практика", 5, AlreadyOn: false);
        var cut = RenderCard([student], student.ActorId.Value, choices: [plan]);
        _people.EnrolRefusal = FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Enrollment.NoOpenTeacherEdge;

        cut.WaitForAssertion(() => cut.Find("[data-testid=my-student-card-enrol]"));
        cut.Find("[data-testid=my-student-card-enrol]").Click();
        cut.WaitForAssertion(() => cut.Find("[data-testid=enrol-plan-option]"));
        cut.Find("[data-testid=enrol-plan-option]").Click();

        cut.WaitForAssertion(() => Assert.Equal("You can only enrol your own students.", cut.Find("[data-testid=enrol-plan-error]").TextContent));
        Assert.Null(_people.EnrolledInto);
        Assert.NotEmpty(cut.FindAll("[data-testid=enrol-plan-option]"));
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

    private void PressInvite(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.IconName == "schedule"));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "schedule").OnClick.InvokeAsync());
    }

    [Fact]
    public void AnOpenInvitationIsAnInvitedRowWithTheClassAndTheDeadline()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value, invited: [new OpenInvitationView(Guid.NewGuid(), "Вечірня віньяса", Now.AddDays(3), Now.AddDays(2))]);

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Find("[data-testid=my-student-card-invited] .tc-line-v").TextContent));
        Assert.Contains("waiting until", cut.Find("[data-testid=my-student-card-invited] .tc-line-v").TextContent);
    }

    [Fact]
    public void WithoutAnInvitationThereIsNoInvitedRow()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-invited]"));
    }

    [Fact]
    public void TheInviteKeyOpensTheClassesWithSeats_AndAClassThatIsHeldOrFullIsMutedWithItsReason()
    {
        var student = Row(channelOpen: true);
        var free = new InvitableClass(Guid.NewGuid(), "Вечірня віньяса", Now.AddDays(3), 7, 10, InvitableClassState.Free, null);
        var booked = new InvitableClass(Guid.NewGuid(), "Ранкова практика", Now.AddDays(4), 5, 10, InvitableClassState.AlreadyBooked, null);
        var invited = new InvitableClass(Guid.NewGuid(), "Практика в парку", Now.AddDays(5), 5, 10, InvitableClassState.AlreadyInvited, Now.AddDays(4));
        var full = new InvitableClass(Guid.NewGuid(), "Хатха", Now.AddDays(6), 0, 10, InvitableClassState.Full, null);
        var cut = RenderCard([student], student.ActorId.Value, classes: [free, booked, invited, full]);

        PressInvite(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=invite-class-option]")));
        Assert.Contains("7 of 10 free", cut.Find("[data-testid=invite-class-option]").TextContent);
        var muted = cut.FindAll("[data-testid=invite-class-off]").Select(e => e.TextContent).ToList();
        Assert.Equal(3, muted.Count);
        Assert.Contains(muted, t => t.Contains("is already booked"));
        Assert.Contains(muted, t => t.Contains("is already invited"));
        Assert.Contains(muted, t => t.Contains("no seats left"));
    }

    [Fact]
    public void PickingAClassInvitesAtOnce_TheSheetCloses_AndTheInvitedRowAppears()
    {
        var student = Row(channelOpen: true);
        var free = new InvitableClass(Guid.NewGuid(), "Вечірня віньяса", Now.AddDays(3), 7, 10, InvitableClassState.Free, null);
        var cut = RenderCard([student], student.ActorId.Value, classes: [free]);

        PressInvite(cut);
        cut.WaitForAssertion(() => cut.Find("[data-testid=invite-class-option]"));
        cut.Find("[data-testid=invite-class-option]").Click();

        Assert.Equal(free.SlotId, _invites.InvitedTo);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=invite-class-option]")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-invited]")));
    }

    [Fact]
    public void WithoutClassesTheInviteSheetSaysSo()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        PressInvite(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=invite-class-empty]")));
    }

    [Fact]
    public void TheCardDrawsNoKeysOfItsOwn_TheyAreTheDocksAndSoThePanelFoot()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-desk-acts]"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.Current!.HiddenOnDesktop);
        var keys = dock.AllKeys();
        Assert.Equal(["back-arrow", "more", "schedule"], keys.Select(k => k.IconName));
        Assert.Equal(DockKeyKind.Primary, keys.Single(k => k.IconName == "schedule").Kind);
    }

    [Fact]
    public void TheInviteKeyOpensTheClassSheet()
    {
        var student = Row(channelOpen: true);
        var free = new InvitableClass(Guid.NewGuid(), "Вечірня віньяса", Now.AddDays(3), 7, 10, InvitableClassState.Free, null);
        var cut = RenderCard([student], student.ActorId.Value, classes: [free]);

        PressInvite(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=invite-class-option]")));
    }

    [Fact]
    public void WithoutAnOpenChannelThereIsNoInviteKey()
    {
        var student = Row(channelOpen: false);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.DoesNotContain("schedule", Services.GetRequiredService<ShellDockState>().AllKeys().Select(k => k.IconName));
    }

    [Fact]
    public void ThePaidLineGivesTheLastPaymentToThisTeacher()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value, paid: new StudentLastPayment(25000, Now.AddDays(-20)));

        cut.WaitForAssertion(() => Assert.Contains("250", cut.Find("[data-testid=my-student-card-paid] .tc-line-v").TextContent));
    }

    [Fact]
    public void WithoutAPaymentThereIsNoPaidLine()
    {
        var student = Row(channelOpen: true);
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-name]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-paid]"));
    }

    [Theory]
    [InlineData(PersonSource.InPerson, "in person", null)]
    [InlineData(PersonSource.Online, "online class", null)]
    [InlineData(PersonSource.Studio, "at a studio", "Простір Дихання")]
    public void TheFromBlockSaysHowThePersonCame_AndForAStudioClassThatTheStudiosNotesAreNotHere(PersonSource source, string first, string? studio)
    {
        // No open channel: the list beside the card then draws no swipe key, which would need its own script module.
        var student = Row(channelOpen: false) with { Source = source, PlaceName = studio };
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Contains(first, cut.Find("[data-testid=my-student-card-from]").TextContent));
        if (studio is not null)
            Assert.Contains(studio, cut.Find("[data-testid=my-student-card-from]").TextContent);
    }

    private sealed class FakeInvites(IReadOnlyList<InvitableClass> classes, IReadOnlyList<OpenInvitationView> invited) : ITeacherInvitationClient
    {
        private IReadOnlyList<OpenInvitationView> _invited = invited;

        public Guid? InvitedTo { get; private set; }

        public Task<IReadOnlyList<InvitableClass>> GetClassChoicesAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken) => Task.FromResult(classes);

        public Task<IReadOnlyList<OpenInvitationView>> GetOpenInvitationsAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken) => Task.FromResult(_invited);

        public Task InviteAsync(PlatformActorId teacher, PlatformActorId student, Guid slotId, CancellationToken cancellationToken)
        {
            InvitedTo = slotId;
            var chosen = classes.Single(c => c.SlotId == slotId);
            _invited = [new OpenInvitationView(Guid.NewGuid(), chosen.Title, chosen.StartUtc, chosen.StartUtc.AddDays(-1))];
            return Task.CompletedTask;
        }
    }

    // D52-V3 (boards MyStudentCardAsk, MyStudentCardAsked, MyStudentCardAskDeclined): where the contact is closed «Подзвонити» gives its place to «Попросити контакти»; asked, it is a quiet cell with the state.
    private FlowOS.Web.Relationships.IContactAskClient SetUpAsk(FlowOS.Modules.Relationships.Application.Queries.ContactAskState state, bool flagOn = true)
    {
        var ask = NSubstitute.Substitute.For<FlowOS.Web.Relationships.IContactAskClient>();
        NSubstitute.SubstituteExtensions.Returns(
            ask.GetStateForTeacherAsync(NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(state));
        Services.AddSingleton(ask);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AccountSpaceContactSharing)
            : new OffReleaseFlagGate());
        return ask;
    }

    private static PersonRowDto ClosedContactRow() => Row(channelOpen: true) with { ContactShared = false };

    [Fact]
    public void WhereTheContactIsClosed_TheAskButtonStandsAndSendsAtOnceWithNoReason()
    {
        var ask = SetUpAsk(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.None);
        var student = ClosedContactRow();
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-ask]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-call]"));

        cut.Find("[data-testid=my-student-card-ask]").Click();

        cut.WaitForAssertion(() => NSubstitute.SubstituteExtensions.Received(ask, 1).SendForTeacherAsync(NSubstitute.Arg.Any<PlatformActorId>(), student.ActorId, null, NSubstitute.Arg.Any<CancellationToken>()));
    }

    [Theory]
    [InlineData(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Sent, "запит надіслано", "request sent")]
    [InlineData(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Declined, "запит відхилено", "request declined")]
    public void AfterTheAsk_TheCellIsNotAButton_AndSaysWhereItStands(FlowOS.Modules.Relationships.Application.Queries.ContactAskState state, string uk, string en)
    {
        SetUpAsk(state);
        var student = ClosedContactRow();
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Contains(cut.Find("[data-testid=my-student-card-asked]").TextContent, new[] { uk, en }));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-ask]"));
        Assert.Equal("SPAN", cut.Find("[data-testid=my-student-card-asked]").TagName);
    }

    // D52-X7a (board MyStudentCardAskExpired): an ask nobody answered for 30 days reads «запит без відповіді» in the body, and the button is back so the teacher can ask again.
    [Fact]
    public void AfterAnAskNobodyAnswered_TheBodySaysSo_AndTheAskButtonIsBack()
    {
        var ask = SetUpAsk(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Expired);
        var student = ClosedContactRow();
        var cut = RenderCard([student], student.ActorId.Value);

        cut.WaitForAssertion(() => Assert.Contains(cut.Find("[data-testid=my-student-card-contacts] .tc-line-v").TextContent, new[] { "запит без відповіді", "no answer to the request" }));
        Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-ask]"));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-asked]"));

        cut.Find("[data-testid=my-student-card-ask]").Click();
        cut.WaitForAssertion(() => NSubstitute.SubstituteExtensions.Received(ask, 1).SendForTeacherAsync(NSubstitute.Arg.Any<PlatformActorId>(), student.ActorId, null, NSubstitute.Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void WhenThePhoneIsShared_ThereIsNoAskCell()
    {
        SetUpAsk(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.None);
        var shared = Row(channelOpen: true);
        var cut = RenderCard([shared], shared.ActorId.Value, phone: "+380671234567");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=my-student-card-call]")));
        Assert.Empty(cut.FindAll("[data-testid=my-student-card-ask]"));
    }

    private sealed class FakePeople(IReadOnlyList<PersonRowDto> students, string? phone, StudentNextClass? next, string? note, IReadOnlyList<PlanChoice> choices) : IPeopleClient
    {
        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken) =>
            FailingReads > 0 && FailingReads-- > 0 ? throw new InvalidOperationException("read failed") : Task.FromResult(query.Relation == PeopleRelationFilter.Followers
                ? new PeoplePageDto(Followers, Followers.Count, new PeopleCountsDto(students.Count, 0, Followers.Count, 0, 0))
                : new PeoplePageDto(students, students.Count, new PeopleCountsDto(students.Count, 0, Followers.Count, 0, 0)));

        public Task<StudentNextClass?> GetTeacherStudentNextClassAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(next);

        public StudentLastPayment? LastPayment { get; set; }

        public IReadOnlyList<PersonRowDto> Followers { get; set; } = [];


        public Task<StudentLastPayment?> GetTeacherStudentLastPaymentAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(LastPayment);

        public IReadOnlyList<StudentVisit> Visits { get; set; } = [];

        public Task<IReadOnlyList<StudentVisit>> GetTeacherStudentVisitsAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(Visits);

        public string? SavedNote { get; private set; }

        public Guid? EnrolledInto { get; private set; }

        public Task<IReadOnlyList<PlanChoice>> GetTeacherPlanChoicesAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) => Task.FromResult(choices);

        public string? EnrolRefusal { get; set; }

        public Task EnrolTeacherStudentIntoPlanAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid learningPathId, CancellationToken cancellationToken)
        {
            if (EnrolRefusal is not null)
                throw new InvalidOperationException(EnrolRefusal);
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
