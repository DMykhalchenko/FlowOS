using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #11745 — boards TeacherPayRules, TeacherPayRulesCashLocked, TeacherPayRulesOnSiteLocked.
public sealed class TeacherPaymentRulesGroupTests : FlowOSTestContext
{
    private string T(string key) => Services.GetRequiredService<IStringLocalizer<SharedResource>>()[key].Value;

    private FakePractitionerPaymentRulesClient Rules => Services.GetRequiredService<FakePractitionerPaymentRulesClient>();

    private IRenderedComponent<TeacherPaymentRulesGroup> Render(PractitionerPaymentPolicyView own, bool terminal, bool online)
    {
        Rules.Current = own;
        return Render<TeacherPaymentRulesGroup>(p => p
            .Add(c => c.ActorId, Guid.NewGuid()).Add(c => c.HasTerminal, terminal).Add(c => c.HasOnlineProvider, online));
    }

    private static string Checked(IRenderedComponent<TeacherPaymentRulesGroup> cut, string testId) => cut.Find($"[data-testid={testId}]").GetAttribute("aria-checked")!;

    [Fact]
    public void NothingSet_ReadsAsLikeTheSpace_WithCashOn()
    {
        var cut = Render(PractitionerPaymentPolicyView.NothingSet, terminal: true, online: true);

        Assert.Equal("true", Checked(cut, "teacher-when-space"));
        Assert.Equal("false", Checked(cut, "teacher-when-onsite"));
        Assert.Equal("true", cut.Find("[data-testid=teacher-cash-switch]").GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task ChoosingATiming_IsSavedAtOnce_KeepingTheCashWord_AndLikeTheSpaceClearsIt()
    {
        var cut = Render(new(null, false), terminal: true, online: true);

        await cut.Find("[data-testid=teacher-when-online]").ClickAsync(new());
        Assert.Equal(new PractitionerPaymentPolicyView(PaymentTimingPolicy.Required, false), Rules.Current);
        Assert.Equal("true", Checked(cut, "teacher-when-online"));

        await cut.Find("[data-testid=teacher-when-space]").ClickAsync(new());
        Assert.Equal(new PractitionerPaymentPolicyView(null, false), Rules.Current);
    }

    [Fact]
    public async Task CashOff_IsSavedAtOnce_WithTheTimingKept()
    {
        var cut = Render(new(PaymentTimingPolicy.Optional, null), terminal: true, online: true);

        await cut.Find("[data-testid=teacher-cash-switch]").ClickAsync(new());

        Assert.Equal(new PractitionerPaymentPolicyView(PaymentTimingPolicy.Optional, false), Rules.Current);
        Assert.Contains(T("PaymentsSettings.TeacherCashOffSub"), cut.Markup);
    }

    // Board TeacherPayRulesCashLocked: no terminal and no online provider — the only way left is cash.
    [Fact]
    public async Task WithNoTerminalAndNoOnlineProvider_CashCannotBeSwitchedOff_AndTheRowSaysWhy()
    {
        var cut = Render(PractitionerPaymentPolicyView.NothingSet, terminal: false, online: false);

        await cut.Find("[data-testid=teacher-cash-switch]").ClickAsync(new());

        Assert.Equal(0, Rules.Writes);
        Assert.Equal("true", cut.Find("[data-testid=teacher-cash-switch]").GetAttribute("aria-checked"));
        Assert.Contains(T("PaymentsSettings.TeacherCashLockedSub"), cut.Markup);
    }

    // The provider is connected, but the rule is «На місці»: the card is not offered, so cash is again the only way.
    [Fact]
    public async Task WithAnOnSiteRule_AndNoTerminal_CashCannotBeSwitchedOff_EvenWithAnOnlineProvider()
    {
        var cut = Render(new(PaymentTimingPolicy.Off, null), terminal: false, online: true);

        await cut.Find("[data-testid=teacher-cash-switch]").ClickAsync(new());

        Assert.Equal(0, Rules.Writes);
    }

    [Fact]
    public async Task WithAnOnlineProviderAndAnOpenRule_CashCanBeSwitchedOff()
    {
        var cut = Render(new(PaymentTimingPolicy.Optional, null), terminal: false, online: true);

        await cut.Find("[data-testid=teacher-cash-switch]").ClickAsync(new());

        Assert.Equal(1, Rules.Writes);
    }

    // Board TeacherPayRulesOnSiteLocked: cash off and no terminal — «На місці» would leave nothing to pay with.
    [Fact]
    public async Task WithCashOffAndNoTerminal_OnSiteCannotBeChosen_AndTheRowSaysWhy()
    {
        var cut = Render(new(null, false), terminal: false, online: true);

        await cut.Find("[data-testid=teacher-when-onsite]").ClickAsync(new());

        Assert.Equal(0, Rules.Writes);
        Assert.Equal("true", cut.Find("[data-testid=teacher-when-onsite]").GetAttribute("aria-disabled"));
        Assert.Contains(T("PaymentsSettings.TeacherWhenOnSiteLocked"), cut.Find("[data-testid=teacher-when-onsite]").TextContent);
    }

    [Fact]
    public async Task WithCashOffButATerminal_OnSiteCanBeChosen()
    {
        var cut = Render(new(null, false), terminal: true, online: false);

        await cut.Find("[data-testid=teacher-when-onsite]").ClickAsync(new());

        Assert.Equal(new PractitionerPaymentPolicyView(PaymentTimingPolicy.Off, false), Rules.Current);
    }
}
