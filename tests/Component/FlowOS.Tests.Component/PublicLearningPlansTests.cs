// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12528 layer 9 (boards PublicProfilePlans, PublicPlanStart; D52-J) — the published plans over /p and /s, and «Почати». A signed-in visitor is put on the
// plan and lands on it in «Навчання»; a guest signs in first, and the plan starts on the way back only on the mark of the tap.
public sealed class PublicLearningPlansTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());
    private static readonly PlanOwner Owner = PlanOwner.Practitioner(Teacher);
    private const string Base = "/p/maria";

    private static readonly PublicPlanView Basics = new(
        Guid.NewGuid(), "basics", "Vinyasa basics", PathForm.Steps, "Vinyasa", "fire", 0, null, 8,
        [
            new("Breath", PublicStepClosing.Manual, null, null),
            new("First class", PublicStepClosing.Discipline, "Vinyasa", null),
            new("Sun salutes", PublicStepClosing.Series, "Vinyasa", "Tue, Thu 19:00"),
            new("Standing", PublicStepClosing.Manual, null, null),
            new("Balance", PublicStepClosing.Series, "Vinyasa", null),
        ]);

    private static readonly PublicPlanView Levels = new(
        Guid.NewGuid(), "hatha", "Hatha levels", PathForm.Levels, "Hatha", null, 3, null, 0, []);

    private readonly FakePlanStart _client = new();

    public PublicLearningPlansTests() => Services.AddSingleton<IPlanStartClient>(_client);

    private void SignedInAs(PlatformActorId actor) =>
        this.AddAuthorization().SetAuthorized("someone@example.com").SetClaims(new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actor.Value.ToString()));

    private void Guest()
    {
        this.AddAuthorization();
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));
        Services.AddSingleton<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>>(
            Microsoft.Extensions.Options.Options.Create(new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions()));
    }

    private BunitJSModuleInterop SetupIntent(bool taken)
    {
        var module = JSInterop.SetupModule($"./js/plan-intent.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("mark", _ => true).SetVoidResult();
        module.Setup<bool>("take", _ => true).SetResult(taken);
        return module;
    }

    private IRenderedComponent<PublicLearningPlans> Render(bool list = false, string? plan = null, bool resume = false) =>
        Render<PublicLearningPlans>(p => p
            .Add(c => c.Owner, Owner)
            .Add(c => c.OwnerName, "Maria Bondar")
            .Add(c => c.BasePath, Base)
            .Add(c => c.Plans, [Basics, Levels])
            .Add(c => c.ListOpen, list)
            .Add(c => c.PlanSlug, plan)
            .Add(c => c.Resume, resume));

    [Fact]
    public void TheList_RowsSayDisciplineMeasureAndStudents_AndOpenThePlan()
    {
        SignedInAs(Viewer);
        var cut = Render(list: true);

        Assert.Equal("Learning plans", cut.Find(".pp-title").TextContent);
        var rows = cut.FindAll("[data-testid=public-plan-row]");
        Assert.Equal(["Vinyasa · 5 steps · 8 students", "Hatha · 3 levels"], rows.Select(r => r.QuerySelector(".pp-meta")!.TextContent));
        Assert.Equal(["/p/maria?plan=basics", "/p/maria?plan=hatha"], rows.Select(r => r.GetAttribute("href")));
        Assert.Contains("flow-el-fire", rows[0].QuerySelector(".pp-dot")!.ClassName);
    }

    [Fact]
    public void ThePlan_ShowsThreeStepsWithHowEachCloses_AndUnfoldsTheRest()
    {
        SignedInAs(Viewer);
        var cut = Render(plan: "basics");

        Assert.Equal("5 steps", cut.Find("[data-testid=public-plan-measure]").TextContent);
        Assert.Equal(["by hand", "any class · Vinyasa", "series · Tue, Thu 19:00"],
            cut.FindAll("[data-testid=public-plan-step] .pp-step-how").Select(s => s.TextContent));
        Assert.Equal("2 more steps", cut.Find("[data-testid=public-plan-more] span").TextContent);
        Assert.Contains("Progress is seen by you and Maria Bondar.", cut.Find(".pp-note").TextContent);

        cut.Find("[data-testid=public-plan-more]").Click();

        Assert.Equal(5, cut.FindAll("[data-testid=public-plan-step]").Count);
        Assert.Equal("series", cut.FindAll("[data-testid=public-plan-step] .pp-step-how")[4].TextContent);
        Assert.Empty(cut.FindAll("[data-testid=public-plan-more]"));
    }

    [Fact]
    public void SignedIn_Start_PutsTheViewerOnThePlan_AndOpensItInLearning()
    {
        SignedInAs(Viewer);
        var cut = Render(plan: "basics");

        cut.Find("button.pp-start").Click();

        Assert.Equal((Owner, Basics.Id, Viewer), Assert.Single(_client.Started));
        Assert.EndsWith($"/me/feed?group=enrollments&item={_client.EnrollmentId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ARefusal_IsSaid_AndTheViewerStays()
    {
        SignedInAs(Viewer);
        _client.Refusal = "enrollment.path_not_published";
        var cut = Render(plan: "basics");

        cut.Find("button.pp-start").Click();

        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid=public-plan-error]").TextContent));
        Assert.DoesNotContain("/me/feed", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void TheTeacher_SeesTheirOwnPlanWithoutTheKey()
    {
        SignedInAs(Teacher);
        var cut = Render(plan: "basics");

        Assert.Single(cut.FindAll("[data-testid=public-plan-start]"));
        Assert.Empty(cut.FindAll("button.pp-start"));
    }

    [Fact]
    public void AGuest_StartMarksTheTap_AndOpensTheWaysSheet_ThatReturnsToThePlan()
    {
        Guest();
        var intent = SetupIntent(taken: false);
        var cut = Render(plan: "basics");

        cut.Find("button.pp-start").Click();

        Assert.Equal("/p/maria|basics", Assert.Single(intent.Invocations["mark"]).Arguments[0]);
        Assert.Equal("Sign in to start the plan", cut.Find(".ws-title").TextContent);
        Assert.Contains("/p/maria?plan=basics&start=1", cut.Find(".ws-form input[name=ReturnUrl], a.ws-row, [data-return-url]").OuterHtml.Replace("&amp;", "&", StringComparison.Ordinal));
        Assert.Empty(_client.Started);
    }

    [Fact]
    public void TheWayBack_WithTheMarkOfTheTap_StartsThePlan()
    {
        SignedInAs(Viewer);
        SetupIntent(taken: true);

        Render(plan: "basics", resume: true);

        Assert.Equal(Basics.Id, Assert.Single(_client.Started).PlanId);
    }

    [Fact]
    public void TheWayBack_WithoutTheMark_StartsNothing_AndDropsTheMarker()
    {
        SignedInAs(Viewer);
        SetupIntent(taken: false);

        Render(plan: "basics", resume: true);

        Assert.Empty(_client.Started);
        Assert.EndsWith("/p/maria?plan=basics", Services.GetRequiredService<NavigationManager>().Uri);
    }

    private sealed class FakePlanStart : IPlanStartClient
    {
        public List<(PlanOwner Owner, Guid PlanId, PlatformActorId Student)> Started { get; } = [];
        public Guid EnrollmentId { get; } = Guid.NewGuid();
        public string? Refusal { get; set; }

        public Task<IReadOnlyList<PublicPlanView>> GetPlansAsync(PlanOwner owner, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PublicPlanView>>([]);

        public Task<Guid> StartAsync(PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
                throw new InvalidOperationException(Refusal);

            Started.Add((owner, planId, student));
            return Task.FromResult(EnrollmentId);
        }
    }
}
