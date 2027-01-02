// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#14065 — the app's half of the learning plans over a teacher's or a space's page: the site's sheets over the client, for a person who is signed in.</summary>
public sealed class LearningPlanStartTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly PlatformActorId Person = new(Actor);
    private static readonly PublicPlanView Basics = new(Guid.NewGuid(), "basics", "Basics", PathForm.Steps, "Vinyasa", "fire", 0, null, 0, [new("Breath", PublicStepClosing.Manual, null, null)]);

    private readonly ILearningPlanOffersClient _offers = Substitute.For<ILearningPlanOffersClient>();
    private readonly List<string> _closed = [];
    private readonly List<Exception> _told = [];
    private bool _hostAnswers;

    private IRenderedComponent<LearningPlanStart> Open(bool list = false, string? plan = null, PlanPageKind page = PlanPageKind.Teacher, bool own = false)
    {
        Services.AddScoped(_ => _offers);
        return Render<LearningPlanStart>(p => p
            .Add(c => c.ActorId, Actor).Add(c => c.Page, page).Add(c => c.Slug, "maria").Add(c => c.OwnerName, "Maria").Add(c => c.Own, own)
            .Add(c => c.ListOpen, list).Add(c => c.PlanSlug, plan)
            .Add(c => c.OnClose, under => _closed.Add(under))
            .Add(c => c.OnFailure, e => { _told.Add(e); return _hostAnswers; }));
    }

    private void Publishes(params PublicPlanView[] plans) =>
        _offers.GetAsync(Arg.Any<PlanPageKind>(), "maria", Person, Arg.Any<CancellationToken>()).Returns(plans);

    private void Starts(Func<StartedLearningPlan?> answer) =>
        _offers.StartAsync(Arg.Any<PlanPageKind>(), "maria", Basics.Id, Person, Arg.Any<CancellationToken>()).Returns(_ => answer());

    private string Address => Services.GetRequiredService<NavigationManager>().Uri;

    private int Reads => _offers.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(ILearningPlanOffersClient.GetAsync));

    [Fact]
    public void NothingIsRead_UntilASheetIsOpened_AndOneReadServesTheListAndItsPlan()
    {
        Publishes(Basics);
        var cut = Open();
        Assert.Equal((0, string.Empty), (Reads, cut.Markup.Trim()));

        cut.Render(p => p.Add(c => c.ListOpen, true));
        Assert.Equal("/p/maria?plan=basics", cut.Find("[data-testid=public-plan-row]").GetAttribute("href"));

        cut.Render(p => p.Add(c => c.ListOpen, false).Add(c => c.PlanSlug, "basics"));
        Assert.Single(cut.FindAll("[data-testid=public-plan-start]"));
        Assert.Equal(1, Reads);
    }

    [Theory]
    [InlineData(PlanPageKind.Teacher, "/p/maria")]
    [InlineData(PlanPageKind.Space, "/s/maria")]
    public void ASheet_IsClosedByTheHost_WhichIsToldWhatLiesUnderIt(PlanPageKind page, string under)
    {
        Publishes(Basics);
        var cut = Open(list: true, page: page);
        cut.InvokeAsync(() => cut.FindComponent<FlowSheet>().Instance.OnClose.InvokeAsync());

        cut.Render(p => p.Add(c => c.ListOpen, false).Add(c => c.PlanSlug, "basics"));
        cut.InvokeAsync(() => cut.FindComponent<FlowSheet>().Instance.OnClose.InvokeAsync());

        Assert.Equal([under, under + "?sheet=learning"], _closed);
    }

    [Fact]
    public void AStart_PutsThePersonOnThePlan_AndOpensItAmongTheirPlans()
    {
        var enrollment = Guid.NewGuid();
        Publishes(Basics);
        Starts(() => new StartedLearningPlan(enrollment));

        Open(plan: "basics").Find("button.pp-start").Click();

        Assert.EndsWith($"/me/plans?plan={enrollment}", Address, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnswerAfterThePlanWasClosed_TakesThePersonNowhere()
    {
        var answer = new TaskCompletionSource<StartedLearningPlan?>();
        Publishes(Basics);
        _offers.StartAsync(Arg.Any<PlanPageKind>(), "maria", Basics.Id, Person, Arg.Any<CancellationToken>()).Returns(answer.Task);
        var cut = Open(plan: "basics");
        var before = Address;

        cut.Find("button.pp-start").Click();
        cut.Render(p => p.Add(c => c.PlanSlug, null));
        cut.InvokeAsync(() => answer.SetResult(new StartedLearningPlan(Guid.NewGuid())));

        Assert.Equal(before, Address);
    }

    [Fact]
    public void ARefusal_IsSaidInWords_AndALostAnswerCanBeAskedForAgain()
    {
        var answers = new Queue<Func<StartedLearningPlan?>>(
        [
            () => throw new InvalidOperationException(DomainErrorCodes.Enrollment.PathNotPublished),
            () => throw new HttpRequestException("down"),
            () => null,
            () => new StartedLearningPlan(Guid.NewGuid()),
        ]);
        Publishes(Basics);
        Starts(() => answers.Dequeue()());
        var cut = Open(plan: "basics");

        foreach (var said in new[] { "no longer published", "could not be started", "no longer published" })
        {
            cut.Find("button.pp-start").Click();
            Assert.Contains(said, cut.Find("[data-testid=public-plan-error]").TextContent, StringComparison.Ordinal);
        }

        cut.Find("button.pp-start").Click();
        Assert.Contains("/me/plans?plan=", Address, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlansOwnTeacher_HasNoKey()
    {
        Publishes(Basics);

        Assert.Empty(Open(plan: "basics", own: true).FindAll("button.pp-start"));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "gone")]
    public void APlanThePageDoesNotPublish_IsTold(bool list, string? plan)
    {
        Publishes();

        var cut = Open(list, plan);

        Assert.Contains("no longer published", cut.Find("[role=status]").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("button.pp-start"));
    }

    [Fact]
    public void AFailedRead_IsSaid_AndReadAgain()
    {
        _offers.GetAsync(Arg.Any<PlanPageKind>(), "maria", Person, Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => [Basics]);
        var cut = Open(list: true);
        Assert.Empty(cut.FindAll("[data-testid=public-plan-row]"));

        cut.Find("button").Click();

        Assert.Single(cut.FindAll("[data-testid=public-plan-row]"));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer_OnTheReadAndOnTheStart()
    {
        _hostAnswers = true;
        Publishes(Basics);
        Starts(() => throw new HttpRequestException("signed out"));
        var cut = Open(plan: "basics");

        cut.Find("button.pp-start").Click();

        Assert.Single(_told);
        Assert.Empty(cut.FindAll("[data-testid=public-plan-error]"));
    }
}
