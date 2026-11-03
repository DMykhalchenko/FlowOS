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
using FlowOS.Web.Feed;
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
        // #1911 — CollaborationClient now resolves TenantName once server-side; the page just
        // renders whatever the DTO carries, it no longer looks tenants up itself.
        var tenantId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active", tenantName: "Sakura Yoga Studio")],
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Find(".cl-studio-name").TextContent);
    }

    [Fact]
    public void ActiveCollaboration_OffersWriteToTheSpace_AndOnlyAnActiveOne()
    {
        var active = Guid.NewGuid();
        var paused = Guid.NewGuid();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(active, "Active", tenantName: "Простір Дихання"), MakeDto(paused, "Paused", tenantName: "Танцпростір")],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var write = Assert.Single(cut.FindAll("[data-testid=collaboration-write]"));
            Assert.Equal($"/me/messages/c/new?space={active}", write.GetAttribute("href"));
        });
    }

    [Fact]
    public void UnresolvableTenant_FallsBackToGenericLabel_NotRawGuid()
    {
        var tenantId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active", tenantName: "")], // unresolved by CollaborationClient
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Studio", cut.Markup));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Find(".cl-studio-name").TextContent);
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

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-btn--primary")));
        cut.Find(".cl-btn--primary").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("studio_collaboration.not_invited", cut.Markup);
    }

    // #5505 — the sibling test above passes on the ROLE alone, and the role was always right: what was
    // wrong was the TEXT inside it. Every caller assigned its success message on the line after the
    // transition returned, overwriting the localized refusal, so a refused transition rendered
    // «Collaboration accepted.» under role=alert. Assert the words, not the wrapper.
    [Fact]
    public void FailedTransition_ShowsTheRefusal_NotTheSuccessMessage()
    {
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Invited", collaborationId)],
            AcceptThrows = new InvalidOperationException("studio_collaboration.not_invited"),
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-btn--primary")));
        cut.Find(".cl-btn--primary").Click();

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[role=alert]").TextContent;
            Assert.Equal(
                FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.Localize("studio_collaboration.not_invited"),
                banner.Trim());
        });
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

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fp.cl-actions")));
        Assert.Equal(3, cut.FindAll(".fp.cl-actions .cl-btn").Count);
    }

    // #2761 — «Запросити» opens the Host-only «Практики» browse (studio invites practitioner is the only
    // invite direction; a practitioner only accepts). So it shows only while the Host facet is ACTIVE.
    [Fact]
    public void HostFacetActive_ShowsInviteButton()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());
        var cut = RenderPage(AppFacet.Host);

        var invite = cut.Find(".cl-invite");
        Assert.Equal($"/me/feed?group={FeedGroupPolicy.PractitionersId}", invite.GetAttribute("href"));
    }

    // A pure Teacher viewing the studios that invited THEM must not see a Host invite action. D52-N1 / #9332: the question is «does the person
    // hold Host», no longer «is the Host facet active»; a Teacher who also holds Host sees it (CollaborationsPage reads HoldsAsync).
    [Fact]
    public void AccountWithoutHost_HidesInviteButton()
    {
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".cl-invite"));
    }

    // #4715 — a practitioner with no studio at all has no dead end: this link (unlike «Запросити») is
    // always visible regardless of facet or collaboration state. The rent-charges/host-leases links that
    // used to sit beside it moved into the «Студії» feed cell (#6498).
    [Fact]
    public void HostOwnStudioLink_AlwaysVisible_RegardlessOfFacetOrCollaborations()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());
        var cut = RenderPage(AppFacet.Teacher);

        var links = cut.FindAll("a[href='/onboarding/host']");
        Assert.Single(links);
    }

    // #4968 — the empty hint used to read "… once your profile is active", a precondition every
    // viewer of this page has already met: Activate() needs one discipline, SettingsPage activates in
    // the same submit that saves them, and PractitionerGateLayout redirects anyone without them. The
    // guard is on the CLAIM, not the sentence — any future rewording that reintroduces an activation
    // precondition here fails, while an innocent copy edit does not.
    [Fact]
    public void EmptyState_DoesNotClaimTheProfileMustBecomeActive()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());

        var cut = RenderPage(AppFacet.Teacher);

        var hint = cut.Find(".cl-empty-hint").TextContent;
        Assert.NotEmpty(hint);
        Assert.DoesNotContain("profile is active", hint, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("profile becomes active", hint, StringComparison.OrdinalIgnoreCase);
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

    // #6289 — Порука was a bare ⭐ whose meaning lived only in a title=, invisible on touch. A status is text.
    [Fact]
    public void PorukaBadge_SaysWhatItMeans_InText_NotATitle()
    {
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active") with { PorukaGranted = true }],
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-poruka-badge")));
        var badge = cut.Find(".cl-poruka-badge");
        Assert.Null(badge.GetAttribute("title"));
        Assert.Contains("Vouched for by the studio", badge.TextContent);
    }

    // #6312 — «Порука»/«Poruka» read as mutual cover-up or loan-guarantor vocabulary to a Ukrainian
    // reader; the owner-picked replacement is «Студія ручається» / "Vouched for by the studio".
    [Fact]
    public void PorukaBadge_DoesNotShowTheOldWord()
    {
        var client = new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active") with { PorukaGranted = true }],
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-poruka-badge")));
        var badge = cut.Find(".cl-poruka-badge");
        Assert.DoesNotContain("Порук", badge.TextContent);
        Assert.DoesNotContain("Poruka", badge.TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(AppFacet? activeFacet = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        if (activeFacet is { } facet)
            ViewAs(facet);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CollaborationsPage>());
    }

    private static CollaborationDto MakeDto(Guid tenantId, string status, Guid? id = null, string tenantName = "Studio") =>
        new(id ?? Guid.NewGuid(), tenantId, Guid.NewGuid(), Guid.NewGuid(), status, PorukaGranted: false, TenantName: tenantName);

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

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public IReadOnlyList<CollaborationDto> Own { get; set; } = [];
        public Exception? AcceptThrows { get; set; }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(Own);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([.. Own.Where(c => c.Status == "Active")]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(!Own.Any(c => c.Status == "Active"));

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken) =>
            AcceptThrows is not null ? throw AcceptThrows : Task.FromResult(Own.First(c => c.Id == id.Value) with { Status = "Active" });

        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
