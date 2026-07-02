using System.Security.Claims;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1894 — canon violations: filled status pill, card chrome, raw GUID identity, wrong ARIA role,
// raw domain-error text. This covers the render-observable behaviours, not the CSS chrome directly
// (see the CSS-guard style used elsewhere for that).
public sealed class CollaborationsPageTests : FlowOSTestContext
{
    [Fact]
    public void ActiveCollaboration_ShowsResolvedStudioName_NotRawGuid()
    {
        var tenantId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active")],
        };
        var tenants = new FakeTenantRepository();
        tenants.Add(Tenant.Create(new TenantId(tenantId), "Sakura Yoga Studio", "sakura-yoga"));
        Services.AddSingleton<ICollaborationClient>(client);
        Services.AddSingleton<ITenantRepository>(tenants);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Markup);
    }

    [Fact]
    public void UnresolvableTenant_FallsBackToGenericLabel_NotRawGuid()
    {
        var tenantId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active")],
        };
        Services.AddSingleton<ICollaborationClient>(client);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository()); // empty — FindAsync returns null

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Studio", cut.Markup));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Markup);
    }

    [Fact]
    public void FailedTransition_ShowsLocalizedDomainMessage_ViaAlertRole_NotRawErrorCode()
    {
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Invited", collaborationId)],
            AcceptThrows = new InvalidOperationException("studio_collaboration.not_invited"),
        };
        Services.AddSingleton<ICollaborationClient>(client);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-btn--primary")));
        cut.Find(".cl-btn--primary").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("studio_collaboration.not_invited", cut.Markup);
    }

    [Fact]
    public void SuccessfulTransition_UsesStatusRole_NotAlert()
    {
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Invited", collaborationId)],
        };
        Services.AddSingleton<ICollaborationClient>(client);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-btn--primary")));
        cut.Find(".cl-btn--primary").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=status]")));
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void InvitedActions_AreGroupedInsideAFlowPlate()
    {
        var tenantId = Guid.NewGuid();
        var client = new FakeCollaborationClient { Own = [MakeDto(tenantId, "Invited")] };
        Services.AddSingleton<ICollaborationClient>(client);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fp.cl-actions")));
        Assert.Equal(3, cut.FindAll(".fp.cl-actions .cl-btn").Count);
    }

    [Fact]
    public void StatusPillRule_HasNoBackgroundOrPillRadius()
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Pages", "Practitioner", "CollaborationsPage.razor.css"));
        var rule = ExtractRuleBlock(css, ".cl-status-pill");

        Assert.DoesNotContain("background", rule);
        Assert.DoesNotContain("border-radius: 100px", rule);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CollaborationsPage>());
    }

    private static CollaborationDto MakeDto(Guid tenantId, string status, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), tenantId, Guid.NewGuid(), Guid.NewGuid(), status, PorukaGranted: false);

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, @"(?<![\w.\-\]])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        private readonly Dictionary<Guid, Tenant> _byId = [];

        public void Add(Tenant tenant) => _byId[tenant.Id.Value] = tenant;

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken) =>
            Task.FromResult(_byId.GetValueOrDefault(id.Value));

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public IReadOnlyList<CollaborationDto> Own { get; set; } = [];
        public Exception? AcceptThrows { get; set; }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(Own);

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken) =>
            AcceptThrows is not null ? throw AcceptThrows : Task.FromResult(Own.First(c => c.Id == id.Value) with { Status = "Active" });

        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
