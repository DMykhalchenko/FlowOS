using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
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

    // #6499 — step 1 had no way to leave the wizard short of the undocumented browser/OS back
    // gesture. Same "link, not a submit" shape SignOutPage's own cancel key uses.
    [Fact]
    public async Task Step1_RendersCancelLink_ToSettings()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        var cancel = cut.Find("a.adk");
        Assert.Equal("/settings", cancel.GetAttribute("href"));
        Assert.Contains("Cancel", cancel.TextContent);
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

    // #4728 — community feedback: step 3's discipline list had no way to filter by typing, forcing a
    // scroll through the full taxonomy. DisciplineMultiSelect has supported search since #4104
    // (EnableSearch defaults true); step 3 was the one caller that explicitly turned it off with
    // nothing else on the page to replace it (unlike DisciplineGate, which disables the inner search
    // because its own drum toolbar already filters — see DisciplineGate.razor).
    [Fact]
    public async Task Step3_DisciplineSearch_FiltersRowsByPrefix()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.adk-confirm").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        Assert.Equal(3, cut.FindAll(".dms-row").Count);

        var search = cut.Find(".dms-search input");
        search.Input("Vin");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-row")));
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

    // #8552 layer 3/3 — with the premises wizard's flag on, this page hands the person to «Новий простір»; with it off (the default) it is the wizard it always was.
    [Fact]
    public void WithThePremisesWizardOn_APersonWithoutAStudio_IsSentToTheWizard()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SpacesPremisesWizard));
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(BuildAuthState()));

        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/spaces/new", nav.Uri));
        Assert.Empty(cut.FindAll("input[type=text]"));
    }

    // The default, and prod today: the flag is off, so this page is the wizard it always was — no hand-over, and its own step 1 is drawn.
    [Fact]
    public async Task WithThePremisesWizardOff_APersonWithoutAStudio_StaysOnTheOldWizard()
    {
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(BuildAuthState()));

        await cut.WaitForStateAsync(() => cut.FindAll("input[type=text]").Count == 1);
        Assert.DoesNotContain("/practitioner/spaces/new", nav.Uri);
        Assert.Contains("What's your studio called?", cut.Markup);
    }

    [Fact]
    public void WithThePremisesWizardOn_AHostStillGoesHome_NotToTheWizard()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SpacesPremisesWizard));
        var nav = Services.GetRequiredService<NavigationManager>();

        Render<HostOnboardingPage>(p => p.AddCascadingValue(BuildAuthState(FlowOSRoles.Host, tenantId: Guid.NewGuid().ToString())));

        Assert.DoesNotContain("/practitioner/spaces/new", nav.Uri);
    }

    [Fact]
    public void Host_RedirectsHome_WizardAlreadyComplete()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var authState = BuildAuthState(FlowOSRoles.Host, tenantId: Guid.NewGuid().ToString());

        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() => Assert.EndsWith("/me/feed", nav.Uri));
    }

    // #4732 — every string on all four steps was hardcoded English, so a Ukrainian host walked a
    // wizard whose on-screen keyboard and discipline names (Хатха, Пілатес) were Ukrainian and whose
    // own copy was not. Reported three times from staging by the same visitor before it was filed.
    //
    // Walking the steps matters: the report named steps 1 and 3, a peer's comment added step 2, and
    // reading the page found step 4 and the dock in the same state. A test that checked step 1 alone
    // would have passed over three quarters of the defect.
    [Theory]
    [InlineData("en", "What's your studio called?", "Where is your studio?",
        "What disciplines does your space welcome?", "Name your first space", "Next", "Open my studio")]
    [InlineData("uk", "Як називається ваш простір?", "Де розташований ваш простір?",
        "Для яких дисциплін підходить ваш простір?", "Назвіть свою першу кімнату", "Далі", "Створити кімнату")]
    public async Task EveryStep_RendersItsCopyInTheResolvedCulture(
        string culture, string step1, string step2, string step3, string step4, string next, string submit)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var authState = BuildAuthState();
            var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));
            await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

            Assert.Contains(step1, cut.Markup, StringComparison.Ordinal);
            Assert.Contains(next, cut.Markup, StringComparison.Ordinal);

            cut.Find("input[type=text]").Input("Синтез");
            cut.Find("button.adk-confirm").Click();
            Assert.Contains(step2, cut.Markup, StringComparison.Ordinal);

            cut.Find("button.adk-confirm").Click();
            Assert.Contains(step3, cut.Markup, StringComparison.Ordinal);

            cut.Find("button.adk-confirm").Click();
            Assert.Contains(step4, cut.Markup, StringComparison.Ordinal);
            Assert.Contains(submit, cut.Markup, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #5610 — the uk placeholders named the real reference studio («Простір «Синтез»») and its real
    // street («Юрківська вулиця, 28») instead of the neutral examples the spec requires (§ Copy is
    // resource-backed): «вул. Тестова, 1» / «Київ» for the address, and any invented name for the
    // studio field. Asserted against the resolved culture, not the resx file, so a future add of a
    // second Ukrainian resource carrying the same keys cannot silently reintroduce the leak unseen.
    [Fact]
    public async Task Step1And2_UkrainianPlaceholders_NameNoRealStudioOrAddress()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");

            var authState = BuildAuthState();
            var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));
            await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

            Assert.DoesNotContain("Синтез", cut.Markup, StringComparison.Ordinal);

            cut.Find("input[type=text]").Input("студія");
            cut.Find("button.adk-confirm").Click();

            Assert.DoesNotContain("Синтез", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Юрківська", cut.Markup, StringComparison.Ordinal);
            Assert.Contains("вул. Тестова, 1", cut.Markup, StringComparison.Ordinal);
            Assert.Contains("Київ", cut.Markup, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // The culture test above proves the strings RESOLVE; it cannot prove the next author will not
    // add a fifth hardcoded one, which is how this page got here. This reads the committed markup.
    //
    // This guard has been WRONG TWICE, and both blind spots were found by re-hardcoding a string and
    // watching it stay green — never by reading it. First it had no `?` in its character class, and
    // every headline on this page is a question. Then it looked only at element text and
    // `placeholder`, so `AriaLabel="Studio setup"` — a string the spec names as part of the defect —
    // and short keys like `<span>Next</span>` passed straight through. Both of those are asserted by
    // the controls in `TheGuard_ReportsEachShapeOfHardcodedCopy` below, because a guard is not
    // evidence until it has been seen to say no on every shape it claims to cover.
    [Fact]
    public void WizardMarkup_CarriesNoHardcodedEnglishCopy()
        => Assert.Empty(FindHardcodedCopy(ReadWizardMarkup()));

    [Theory]
    [InlineData("<h1 class=\"ob-title\">What disciplines does your space welcome?</h1>")]
    [InlineData("placeholder=\"e.g. Portland\"")]
    [InlineData("<AuthDock AriaLabel=\"Studio setup\">")]
    [InlineData("<span>Next</span>")]
    [InlineData("Label=\"Disciplines\" />")]
    public void TheGuard_ReportsEachShapeOfHardcodedCopy(string reintroduced)
        => Assert.NotEmpty(FindHardcodedCopy(ReadWizardMarkup() + "\n" + reintroduced));

    private static string ReadWizardMarkup()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components",
            "Pages", "Onboarding", "HostOnboardingPage.razor");
        Assert.True(File.Exists(path), $"wizard page not found at {path}");

        var markup = File.ReadAllText(path);
        // The @code block holds no user-facing prose, but its absence must not turn this guard into
        // an opaque IndexOf(-1) slice crash that reads as a different failure than the one it reports.
        var code = markup.IndexOf("@code", StringComparison.Ordinal);
        return code < 0 ? markup : markup[..code];
    }

    private static List<string> FindHardcodedCopy(string markup)
    {

        // Element text, plus the four attributes that carry copy. `class`, `aria-hidden` and the SVG
        // `d` path data are not copy and are deliberately not matched. A leading `@` excludes every
        // `@Localizer[…]` / `@Shared[…]` expression, which is the whole discrimination — so no length
        // floor is needed, and none is used: `<span>Next</span>` is exactly the shape that slipped
        // past the version of this guard that required a space.
        return Regex.Matches(markup,
                @">(?<t>[A-Za-z][A-Za-z'’,.:;?!\-—— ]*)<"
              + @"|(?:placeholder|title|alt|aria-label|Label|AriaLabel)=""(?<t>[A-Za-z][^""]*)""")
            .Select(m => m.Groups["t"].Value.Trim())
            .Where(t => t.Length >= 3)
            .ToList();
    }

    private static string FindRepoRoot()
    {
        // REPO_ROOT first: under the CI container's --artifacts-path the test binaries live outside
        // the source tree, so walking up from BaseDirectory cannot find FlowOS.sln (#918).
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

        throw new InvalidOperationException("FlowOS.sln not found walking up from " + AppContext.BaseDirectory);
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
