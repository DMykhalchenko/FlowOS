using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Onboarding;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class HostOnboardingPageTests : FlowOSTestContext
{
    public HostOnboardingPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeTaxonomyReader());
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
        // FlowOS#4104 — disciplines render via DisciplineMultiSelect (Inline mode, component-canon §2):
        // flat feed line-rows, not checkbox chips. The ONE native checkbox on the surface is select-all
        // (§2's Checkbox rule); discipline rows themselves stay check-glyph rows, never checkbox inputs.
        Assert.Single(cut.FindAll("input[type=checkbox]"));
        Assert.Equal(3, cut.FindAll("button.dms-row").Count);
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

        var row = cut.FindAll("button.dms-row").First();
        Assert.Equal("false", row.GetAttribute("aria-pressed"));

        row.Click();

        cut.WaitForAssertion(() =>
        {
            var toggled = cut.FindAll("button.dms-row").First();
            Assert.Equal("true", toggled.GetAttribute("aria-pressed"));
            // Selecting adds BOTH "dms-on" and the element class together (component-canon §2 — the
            // plane is the element tone; DisciplineMultiSelect only carries the class once selected,
            // same as DisciplineChips, unlike the retired onboarding-only .ob-disc-row which always
            // carried it). "dms-on" rather than a bare "on" — the scoped-CSS render guard (#3002) caught
            // a bare ".on" colliding with StudioSettingsBody's own Switch ".on" class in the same render.
            var classes = toggled.GetAttribute("class")!.Split(' ');
            Assert.Contains("dms-on", classes);
            Assert.Contains("earth", classes);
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

    private static Task<AuthenticationState> BuildAuthState(string role = FlowOSRoles.Teacher)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Email, "teacher@flowos.local"),
            new Claim(ClaimTypes.Role, role),
        ], "test"));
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
