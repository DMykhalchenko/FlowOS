using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Onboarding;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public sealed class HostOnboardingPageTests : FlowOSTestContext
{
    public HostOnboardingPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeTaxonomyReader());

        // #4743 — FlowOSTestContext installs an always-succeeds IAuthorizationService, which would make
        // every principal here pass the StudioStaff (Host-only) check the wizard-complete guard now runs
        // through IClientPermissionCheck, quietly turning Teacher_WithTenantClaim_ButNoHostRole below
        // green against the exact defect it exists to catch. That test IS the allow/deny split, so it
        // needs real policies, per the base stub's own comment.
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(FlowOSAuthorizationPolicies.Configure);
    }

    [Fact]
    public async Task Step1_PlaceName_RendersInputAndNextButton()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        Assert.Contains("What's your studio called?", cut.Markup);
        Assert.Single(cut.FindAll("button.adk-confirm"));
    }

    [Fact]
    public async Task Step1_NextButton_DisabledUntilNameEntered()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("button.adk-confirm") is not null);

        var btn = cut.Find("button.adk-confirm");
        Assert.True(btn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task Step1_AdvancesToStep2_WhenNameEntered()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        cut.Find("input[type=text]").Input("Serene Flow Studio");
        cut.Find("button.adk-confirm").Click();

        cut.WaitForAssertion(() => Assert.Contains("Where is your studio?", cut.Markup));
    }

    [Fact]
    public async Task Step3_RendersDisciplineRows_NoFormYet()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        // Navigate to step 3.
        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        // #2564 — disciplines is no longer the terminal step; the submitting form lives on step 4.
        Assert.DoesNotContain("action=\"/account/complete-host-onboarding\"", cut.Markup);
        // FlowOS#4118 — disciplines render via DisciplineMultiSelect (Inline mode, component-canon §2):
        // every row IS a checkbox now (select-all + one per discipline), each also carrying a small
        // element-identity dot — supersedes #4104's check-glyph-row law.
        Assert.Equal(4, cut.FindAll("input[type=checkbox]").Count); // select-all + 3 discipline rows
        Assert.Equal(3, cut.FindAll(".dms-row").Count);
        Assert.Contains("Next", cut.Markup);
    }

    [Fact]
    public async Task Step3_DisciplineRow_TogglesSelected_WithElementTone()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        var row = cut.FindAll(".dms-row").First();
        Assert.False(row.QuerySelector("input")!.HasAttribute("checked"));

        row.QuerySelector("input")!.Change(true);

        cut.WaitForAssertion(() =>
        {
            var toggled = cut.FindAll(".dms-row").First();
            Assert.True(toggled.QuerySelector("input")!.HasAttribute("checked"));
            // Selecting adds "dms-on" to the row (FlowOS#4118 — "dms-on" rather than a bare "on": the
            // scoped-CSS render guard (#3002) caught a bare ".on" colliding with StudioSettingsBody's
            // own Switch ".on" class in the same render) and the element tone moves to the row's
            // .dms-dot span, not the row itself (unlike #4104's retired check-glyph-row law).
            Assert.Contains("dms-on", toggled.ClassList);
            Assert.Contains("dms-dot--earth", toggled.QuerySelector(".dms-dot")!.ClassList);
        });
    }

    // #2564 — the wizard's new terminal step: the host names their first space instead of discovering
    // a hardcoded default afterward. The form (and its hidden PlaceName/StreetAddress/Disciplines
    // inputs carried from earlier steps) only appears here now.
    [Fact]
    public async Task Step4_RendersSpaceForm_WithAllHiddenInputsAndSubmit()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Serene Flow Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Name your first space"));

        Assert.Contains("action=\"/account/complete-host-onboarding\"", cut.Markup);
        var form = cut.Find("form");
        Assert.NotNull(form.QuerySelector("input[name=PlaceName]"));
        Assert.NotNull(form.QuerySelector("input[name=StreetAddress]"));
        Assert.NotNull(form.QuerySelector("input[name=AddressLocality]"));
        Assert.NotNull(form.QuerySelector("input[name=SpaceName]"));
        Assert.NotNull(form.QuerySelector("input[name=SpaceCapacity]"));
        Assert.Contains("Open my studio", cut.Markup);
    }

    [Fact]
    public async Task Step4_SpaceNameInput_DefaultsToPlaceholderOfStudioName_WhenLeftBlank()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Serene Flow Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Name your first space"));

        var hiddenSpaceName = cut.Find("form").QuerySelector("input[name=SpaceName]");
        Assert.Equal("Serene Flow Studio", hiddenSpaceName!.GetAttribute("value"));
    }

    [Fact]
    public async Task Step3_BackButton_ReturnsToStep2()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        var backBtn = cut.FindAll("button.adk:not(.adk-confirm)").First();
        backBtn.Click();

        cut.WaitForAssertion(() => Assert.Contains("Where is your studio?", cut.Markup));
    }

    // #2562 — the wizard used to demand the Teacher role and redirect anyone else to /me/settings, SILENTLY,
    // while the settings ring offered the «Активувати студію» card to exactly those users. A student clicked
    // it and landed back where they started, with no word said. That is what the owner saw as "the wizard
    // broke".
    //
    // Every other test in this class signs in as a Teacher — so the suite could only ever watch the wizard
    // work for the one person able to reach it, and the closed loop was invisible to it. This is the test
    // that was missing, not a test that was wrong.
    [Fact]
    public async Task Student_WithoutTeacherRole_ReachesTheWizard()
    {
        var authState = BuildAuthState(FlowOSRoles.Student);
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        Assert.Contains("What's your studio called?", cut.Markup);
    }

    // #4743 — the guard used to redirect on the mere presence of a tenant_id claim, which a Teacher
    // collaborating inside another tenant also carries. That bounced them to /admin/crm, which then
    // 403s via the StudioStaff policy (Host role required) — a dead end reached through the very link
    // meant to open a self-host path. Only the Host role means "this wizard already ran".
    [Fact]
    public async Task Teacher_WithTenantClaim_ButNoHostRole_ReachesTheWizard()
    {
        var authState = BuildAuthState(FlowOSRoles.Teacher, tenantId: Guid.NewGuid().ToString());
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        Assert.Contains("What's your studio called?", cut.Markup);
    }

    [Fact]
    public void Host_RedirectsToAdminCrm_WizardAlreadyComplete()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var authState = BuildAuthState(FlowOSRoles.Host, tenantId: Guid.NewGuid().ToString());

        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() => Assert.EndsWith("/admin/crm", nav.Uri));
    }

    private static Task<AuthenticationState> BuildAuthState(string role = FlowOSRoles.Teacher, string? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "teacher@flowos.local"),
            new(ClaimTypes.Role, role),
        };
        if (tenantId is not null)
            claims.Add(new Claim("tenant_id", tenantId));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
        [
            new("Hatha Yoga", "Earth"),
            new("Vinyasa", "Wood"),
            new("Yin Yoga", "Metal"),
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            foreach (var e in Entries)
            {
                if (string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase))
                {
                    element = e.Element;
                    return true;
                }
            }
            element = string.Empty;
            return false;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
    }
}
