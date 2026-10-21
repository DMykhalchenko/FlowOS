using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3015 — the account menu (now the role badge, #7053) offered «Вчитель / Практик» (a NOUN, borrowed from the /activate page's card
// headings) one hairline below the switch row's «Викладач», rendered with identical markup. A student
// therefore saw two near-synonymous nouns: one puts on a hat you own, the other CREATES a role you do
// not have, and nothing said which was which.
//
// Canon had specified the answer all along (AccountRoleRows spec / #2890 — «стати викладачем»,
// «відкрити студію»; mockup — a ＋ crest and the take accent). This was code drifting from canon, not an
// open design question, which is why the fix changed no spec.
//
// Split deliberately: the LABEL is chosen in MainLayout, the VISUAL DISTINCTION lives in the component.
// They failed independently and a single test over one of them would have left the other free to regress.
public sealed class AccountRoleActivationRowTests : FlowOSTestContext
{
    // The row a person actually reads. Asserted under the Ukrainian culture on purpose: under `en` the
    // retired key and the correct one both render plausible English, so an en-only assertion passes on
    // the defect.
    [Theory]
    [InlineData("uk", "Стати викладачем")]
    [InlineData("en", "Become a teacher")]
    public void TheTeacherActivationRow_IsNamedAsAnAction(string culture, string expected)
    {
        InCulture(culture, () =>
        {
            var panel = OpenRoleBadge();

            Assert.Contains(expected, panel, StringComparison.Ordinal);
        });
    }

    // The precise defect, named: the retired noun must not come back. The test above would still pass if
    // both labels were rendered.
    [Fact]
    public void TheActivationRow_NoLongerBorrowsTheActivatePageCardHeading()
    {
        InCulture("uk", () =>
        {
            var panel = OpenRoleBadge();

            Assert.DoesNotContain("Вчитель / Практик", panel, StringComparison.Ordinal);
            Assert.DoesNotContain("Студія / Хост", panel, StringComparison.Ordinal);
        });
    }

    // The visual half — a switch row and an activation row must not be the same object on screen.
    [Fact]
    public void AnActivationRow_IsMarkedApartFromASwitchRow()
    {
        var cut = RenderMenuWith(
            held: [new FacetOption(AppFacet.Student, "Учень"), new FacetOption(AppFacet.Teacher, "Викладач")],
            activatable: [new FacetActivation(AppFacet.Host, "Відкрити студію", IsPost: false, "/onboarding/host")]);

        var activationRows = cut.FindAll(".arr-row--activate");
        var switchRows = cut.FindAll(".arr-row:not(.arr-row--activate)");

        Assert.Single(activationRows);
        Assert.Contains("Відкрити студію", activationRows[0].TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(switchRows);
    }

    // The shared component-test context registers an authorization stub that ALLOWS every policy, so a
    // test user "holds" Teacher and Host and MainLayout offers no activation at all — the section under
    // test would simply not render. A student who holds neither is the only person this bug can reach.
    private string OpenRoleBadge()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");       // the account screen draws the theme switch
        Services.AddScoped<IClientPermissionCheck>(_ => new HoldsNothingElse());
        var shell = RenderShell();
        return shell.Find(".arr").InnerHtml;
    }

    private IRenderedComponent<AccountRoleRows> RenderMenuWith(
        IReadOnlyList<FacetOption> held, IReadOnlyList<FacetActivation> activatable)
        => Render<AccountRoleRows>(p => p
            .Add(c => c.AriaLabel, "Account")
            .Add(c => c.HeldFacets, held)
            .Add(c => c.ActivatableFacets, activatable)
            .Add(c => c.ActiveFacetValue, AppFacet.Student));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Student")], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder =>
                {
                    builder.OpenComponent<FlowOS.Web.Components.Pages.Account.AccountPage>(0);
                    builder.CloseComponent();
                }))));
    }

    private sealed class HoldsNothingElse : IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(false);
    }

    private static void InCulture(string culture, Action body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
