using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6954 — «Плани навчання» catalogue body, the plan index moved out of the «Шляхи» feed cell into the
// settings tree (Викладач → Плани навчання). Reads the actor's OWN plans (PlanOwner.Practitioner). A plan
// row opens the LearningPathDetail sheet (a button, not a link) — the editor is one «Редагувати» away
// inside it; the add-row navigates straight to the create route.
public sealed class LearningPathsSettingsBodyTests : FlowOSTestContext
{
    private readonly ILearningPathClient _client = Substitute.For<ILearningPathClient>();

    public LearningPathsSettingsBodyTests()
    {
        Services.AddSingleton(_client);
    }

    private static LearningPathListItemDto Plan(Guid id, string title, string status, int steps) =>
        new(id, title.ToLowerInvariant().Replace(' ', '-'), title, status, steps, null, DateTimeOffset.UtcNow);

    [Fact]
    public void RendersOwnPlans_AddRowNavigates_PlanRowsOpenTheSheet()
    {
        var id = Guid.NewGuid();
        _client.GetOwnedPathsAsync(Arg.Any<PlanOwner>(), Arg.Any<LearningPathStatus?>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<LearningPathListItemDto>.From([Plan(id, "Привітальна серія", "Published", 3)], 1, PageRequest.Of(1, 500)));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Привітальна серія", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            // The add-row is a link straight to the create route.
            Assert.Contains("/practitioner/learning-paths/new", cut.FindAll("a.asr").Select(a => a.GetAttribute("href")));
            // A plan row opens the detail sheet — a button (OnClick), not a navigating anchor.
            Assert.NotEmpty(cut.FindAll("button.asr"));
        });
    }

    [Fact]
    public void NoPlans_RendersOnlyTheAddRow_NoEmptyParagraph()
    {
        _client.GetOwnedPathsAsync(Arg.Any<PlanOwner>(), Arg.Any<LearningPathStatus?>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<LearningPathListItemDto>.From([], 0, PageRequest.Of(1, 500)));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[aria-busy]"));
            Assert.DoesNotContain("No paths yet", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            Assert.Empty(cut.FindAll("p"));
            Assert.Contains("/practitioner/learning-paths/new", cut.FindAll("a.asr").Select(a => a.GetAttribute("href")));
        });
    }

    [Fact]
    public void LoadFailure_RendersErrorState()
    {
        _client.GetOwnedPathsAsync(Arg.Any<PlanOwner>(), Arg.Any<LearningPathStatus?>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns<PagedResult<LearningPathListItemDto>>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
            Assert.Contains("Couldn't load learning paths", string.Concat(cut.Nodes.Select(n => n.TextContent))));
    }

    [Fact]
    public void StudioMode_ReadsStudioOwnedPlans_AndLinksToTheAdminEditor()
    {
        var tenant = new TenantId(Guid.NewGuid());
        _client.GetOwnedPathsAsync(Arg.Any<PlanOwner>(), Arg.Any<LearningPathStatus?>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<LearningPathListItemDto>.From([Plan(Guid.NewGuid(), "Студійна серія", "Draft", 2)], 1, PageRequest.Of(1, 500)));

        var cut = RenderBody(studioTenant: tenant);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Студійна серія", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            Assert.Contains("/admin/learning-paths/new", cut.FindAll("a.asr").Select(a => a.GetAttribute("href")));
        });
        _client.Received(1).GetOwnedPathsAsync(
            PlanOwner.Studio(tenant), Arg.Any<LearningPathStatus?>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void StudioMode_WithoutTenant_QueriesNothing()
    {
        var cut = RenderBody(studioTenant: null, studio: true);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy]")));
        Assert.Empty(cut.FindAll("p"));
        _client.DidNotReceiveWithAnyArgs().GetOwnedPathsAsync(default!, default, default!, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(TenantId? studioTenant = null, bool studio = false)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<LearningPathsSettingsBody>(c => c
                .Add(b => b.Studio, studio || studioTenant is not null)
                .Add(b => b.Tenant, studioTenant)));
    }
}
