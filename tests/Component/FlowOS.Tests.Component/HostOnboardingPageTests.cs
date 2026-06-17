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
        Assert.Single(cut.FindAll("button.ob-btn--primary"));
    }

    [Fact]
    public async Task Step1_NextButton_DisabledUntilNameEntered()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("button.ob-btn--primary") is not null);

        var btn = cut.Find("button.ob-btn--primary");
        Assert.True(btn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task Step1_AdvancesToStep2_WhenNameEntered()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);

        cut.Find("input[type=text]").Input("Serene Flow Studio");
        cut.Find("button.ob-btn--primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Where is your studio?", cut.Markup));
    }

    [Fact]
    public async Task Step3_RendersForm_WithHiddenInputsAndDisciplineCheckboxes()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        // Navigate to step 3.
        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.ob-btn--primary").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.ob-btn--primary").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        Assert.Contains("action=\"/account/complete-host-onboarding\"", cut.Markup);
        Assert.Contains("input[type=checkbox]", cut.FindAll("input[type=checkbox]").Count > 0 ? "input[type=checkbox]" : "");
        Assert.Equal(3, cut.FindAll("input[type=checkbox]").Count);
        Assert.Contains("Open my studio", cut.Markup);
    }

    [Fact]
    public async Task Step3_BackButton_ReturnsToStep2()
    {
        var authState = BuildAuthState();
        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("input[type=text]") is not null);
        cut.Find("input[type=text]").Input("Studio");
        cut.Find("button.ob-btn--primary").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("Where is your studio?"));
        cut.Find("button.ob-btn--primary").Click();
        await cut.WaitForStateAsync(() => cut.Markup.Contains("What disciplines"));

        var backBtn = cut.FindAll("button.ob-btn--ghost").First();
        backBtn.Click();

        cut.WaitForAssertion(() => Assert.Contains("Where is your studio?", cut.Markup));
    }

    private static Task<AuthenticationState> BuildAuthState()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Email, "teacher@flowos.local"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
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
