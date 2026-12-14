using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Admin.Demand;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X91: Pilates is the unled one beside Hatha because the two families differ; two yoga styles would cover each other.
// D52-X63c (#12156, boards DemandSeekTeacher / SeekTeacherSheet / DeskDemandSeekTeacher): a discipline nobody in the space leads offers «Шукати викладача» instead of «Створити»;
// the sheet publishes one request; an open request replaces the key with its date. Each assertion of presence is paired with the control where the same page, flag or data says the opposite.
public sealed class SeekTeacherDemandTests : FlowOSTestContext
{
    private static readonly SpaceDemandDto Demand = new([], [new DisciplineInterestRow("Pilates", 7), new DisciplineInterestRow("Hatha", 4)]);

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly ISpaceTeacherSeekClient _seek = Substitute.For<ISpaceTeacherSeekClient>();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        bool flagOn = true, string[]? ledDisciplines = null, IReadOnlyList<TeacherSeekRequestDto>? open = null, DemandLeadClass[]? classes = null)
    {
        Services.AddSingleton<ISpaceDemandClient>(new FakeDemandClient());
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeekTeacher) : new OffReleaseFlagGate());
        Services.AddSingleton<ISpaceLeadClient>(new FakeSpaceLeadClient(classes ?? [.. (ledDisciplines ?? []).Select(d => new DemandLeadClass(d, Now.AddDays(2), Guid.NewGuid(), "Leader"))]));
        _seek.GetOpenAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(open ?? []);
        Services.AddScoped(_ => _seek);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<DemandPage>());
    }

    [Fact]
    public void ADisciplineNobodyLeads_OffersTheSeekKey_AndALedOneKeepsCreate()
    {
        var cut = RenderPage(ledDisciplines: ["Hatha"]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=demand-row]").Count));
        Assert.Single(cut.FindAll("button[data-testid=demand-seek-teacher]"));
        Assert.Single(cut.FindAll("a[data-testid=demand-create]"));
        Assert.Contains("discipline=Hatha", cut.Find("a[data-testid=demand-create]").GetAttribute("href"));
    }

    // #12375 — the row, the panel and the sheet read the discipline in Ukrainian; the taxonomy key stays what is matched and linked.
    [Fact]
    public void InUkrainian_TheDisciplineIsNamed_AndTheKeyStaysInTheLink()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var cut = RenderPage(ledDisciplines: ["Hatha"]);

            cut.WaitForAssertion(() => Assert.Equal(["Пілатес", "Хатха"], cut.FindAll(".dem-name").Select(e => e.TextContent.Trim())));
            Assert.Equal("Пілатес", cut.Find(".dgp-title").TextContent.Trim());
            Assert.Contains("discipline=Hatha", cut.Find("a[data-testid=demand-create]").GetAttribute("href"));

            cut.Find("button[data-testid=demand-seek-teacher]").Click();
            cut.WaitForAssertion(() => Assert.Contains("Пілатес", cut.Find("[data-testid=seek-teacher-discipline]").TextContent));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // #12375 gap 2.4, board DeskDemandSeekTeacher: the panel of a discipline nobody leads says so. Its control is the panel of a led one, selected on the same page.
    [Fact]
    public void ThePanelOfAnUnledDiscipline_SaysNobodyLeadsIt_AndALedOneDoesNot()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var cut = RenderPage(ledDisciplines: ["Hatha"]);

            cut.WaitForAssertion(() => Assert.Equal("Інтерес до дисципліни · серед ваших учнів", cut.Find(".dgp-kicker").TextContent.Trim()));
            Assert.Equal("7 учнів вказали в профілі, а в просторі її ніхто не веде", cut.Find(".dgp-lead").TextContent.Trim());
            Assert.Equal(["Хто веде", "Напрям", "Скільки"], cut.FindAll(".dgp-k").Select(e => e.TextContent.Trim()));
            Assert.Contains("ніхто в просторі", cut.Find(".dgp-facts").TextContent);
            Assert.Contains("серед ведучих і інструкторів", cut.Find(".dgp-facts").TextContent);
            Assert.Contains("пілатес", cut.Find(".dgp-facts").TextContent);
            Assert.Equal("Запит побачать викладачі цього напряму у вашому місті й на публічній сторінці. Напрям уже заповнено.", cut.Find(".dgp-note-body").TextContent.Trim());

            cut.FindAll("button[name=demand-choose]")[1].Click();

            Assert.Equal("Інтерес до дисципліни", cut.Find(".dgp-kicker").TextContent.Trim());
            Assert.Equal(["Хто веде", "Скільки"], cut.FindAll(".dgp-k").Select(e => e.TextContent.Trim()));
            Assert.Equal("Leader · хатха", cut.Find("[data-testid=demand-leader]").TextContent.Trim());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void WithTheFlagOff_NoRowOffersTheSeekKey()
    {
        var cut = RenderPage(flagOn: false);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a[data-testid=demand-create]").Count));
        Assert.Empty(cut.FindAll("[data-testid=demand-seek-teacher]"));
        _seek.DidNotReceiveWithAnyArgs().GetOpenAsync(default, default, default);
    }

    [Fact]
    public void AnOpenRequest_ReplacesTheKeyWithItsDate()
    {
        var open = new TeacherSeekRequestDto(
            TeacherSeekRequestId.New(), "Pilates", new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionFormat.Group, TeacherSeekArrangement.InSchedule, 7,
            new DateTimeOffset(2027, 1, 3, 9, 0, 0, TimeSpan.Zero));

        var cut = RenderPage(open: [open]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=demand-seek-open]")));
        Assert.Single(cut.FindAll("button[data-testid=demand-seek-teacher]"));
        Assert.Contains("3", cut.Find("[data-testid=demand-seek-open]").TextContent);
        // The panel of the selected row (the first, Pilates) says the same and offers no key; its control is the row still offering one.
        Assert.Single(cut.FindAll("[data-testid=demand-seek-panel-open]"));
        Assert.Empty(cut.FindAll(".dgp-key"));
    }

    [Fact]
    public void TheSheet_PublishesWhatWasChosen_ForTheDisciplineOfTheRow()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button[data-testid=demand-seek-teacher]").Count));

        cut.FindAll("button[data-testid=demand-seek-teacher]")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("Pilates", cut.Find("[data-testid=seek-teacher-discipline]").TextContent));
        var chips = cut.FindAll(".whc-chip");
        chips.First(c => c.ClassList.Contains("whc-day")).Click();
        cut.FindAll(".whc-chip").First(c => c.ClassList.Contains("whc-part")).Click();
        cut.Find("button[name=seek-teacher-arrangement]:nth-of-type(2)").Click();

        // The dock key is the sheet's own; the test host has none, so the component's publish runs through its dock context.
        var dock = Services.GetRequiredService<ShellDockState>();
        var publish = dock.Current!.Keys!.Single();
        Assert.True(publish.Enabled);
        cut.InvokeAsync(() => publish.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => _seek.Received(1).PublishAsync(
            Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), "Pilates", Arg.Is<SeekWhen>(w => w.Days != SeekDays.None && w.Parts != PartsOfDay.None), SessionFormat.Group,
            TeacherSeekArrangement.HallRent, 7, Arg.Any<CancellationToken>()));
        Assert.Empty(cut.FindAll("[data-testid=seek-teacher-discipline]"));
    }

    [Fact]
    public void TheSheet_CannotPublish_WithoutDaysAndAPartOfTheDay()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button[data-testid=demand-seek-teacher]")));
        cut.FindAll("button[data-testid=demand-seek-teacher]")[0].Click();

        cut.WaitForAssertion(() => Assert.NotNull(Services.GetRequiredService<ShellDockState>().Current));
        Assert.False(Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single().Enabled);
        _seek.DidNotReceiveWithAnyArgs().PublishAsync(default, default, default!, default!, default, default, default, default);
    }

    // D52-X91 (boards DeskDemandLed, DeskDemandLedPast): the sheet names who leads a discipline and the discipline of their classes; the keys of the taxonomy are compared with their family.
    [Fact]
    public void ASlotOfTheFamilyLeadsAnInterestInItsStyle_AndTheSheetNamesTheLeaderWithTheDiscipline()
    {
        InUkrainianTest(() =>
        {
            var cut = RenderPage(classes: [new DemandLeadClass("Yoga", Now.AddDays(3), Guid.NewGuid(), "Марія")]);

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=demand-row]").Count));
            Assert.Single(cut.FindAll("button[data-testid=demand-seek-teacher]"));
            cut.FindAll("button[name=demand-choose]")[1].Click();
            Assert.Equal("Марія · yoga", cut.Find("[data-testid=demand-leader]").TextContent.Trim());
            Assert.Contains("майбутні заняття й за останні 8 тижнів", cut.Find(".dgp-facts").TextContent);
        });
    }

    [Fact]
    public void OnlyPastClassesNameTheLeaderAndSayWhenTheLastOneWas()
    {
        InUkrainianTest(() =>
        {
            var past = Now.AddDays(-11);
            var cut = RenderPage(classes: [new DemandLeadClass("Hatha", past, Guid.NewGuid(), "Олена")]);

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=demand-row]").Count));
            cut.FindAll("button[name=demand-choose]")[1].Click();
            Assert.Matches(@"Останнє заняття — \d{1,2} \p{L}+", cut.Find(".dgp-facts").TextContent.Replace("\u00A0", " "));
        });
    }

    [Fact]
    public void AClassOlderThanEightWeeksLeavesTheDisciplineUnled()
    {
        InUkrainianTest(() =>
        {
            var cut = RenderPage(classes: [new DemandLeadClass("Hatha", Now.AddDays(-60), Guid.NewGuid(), "Олена")]);

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=demand-row]").Count));
            Assert.Equal(2, cut.FindAll("button[data-testid=demand-seek-teacher]").Count);
        });
    }

    private static void InUkrainianTest(Action act)
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try { act(); }
        finally { System.Globalization.CultureInfo.CurrentUICulture = before; }
    }

    private sealed class FakeDemandClient : ISpaceDemandClient
    {
        public Task<SpaceDemandDto> GetAsync(PlatformActorId actor, TenantId space, string timeZoneId, CancellationToken cancellationToken) => Task.FromResult(Demand);
    }
}
