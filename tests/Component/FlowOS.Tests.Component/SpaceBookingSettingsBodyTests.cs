// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6957 — «Простір → Заняття»: the studio's own cancellation-window row, moved out of «Профіль простору». The
// Host-side twin of BookingSettingsBodyTests (the teacher's window for venue-less classes).
public sealed class SpaceBookingSettingsBodyTests : FlowOSTestContext
{
    private const string Field = "input[name='cancellation-window-hours']";

    private readonly TenantId _tenant = TenantId.New();
    private readonly IStudioSettingsClient _client = Substitute.For<IStudioSettingsClient>();
    private readonly IPaymentProviderConnectionsClient _payments = Substitute.For<IPaymentProviderConnectionsClient>();
    private readonly IClassDefaultsClient _defaults = Substitute.For<IClassDefaultsClient>();

    public SpaceBookingSettingsBodyTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_payments);
        Services.AddSingleton(_defaults);
        _defaults.GetForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(ClassDefaults.None);
        _payments.GetPaymentTimingPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(PaymentTimingPolicy.Off);
        _payments.GetTrialClassPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TrialClassPolicyResult.Disabled);
        _payments.SetPaymentTimingPolicyAsync(Arg.Any<Guid>(), Arg.Any<PaymentTimingPolicy>(), Arg.Any<CancellationToken>())
            .Returns(PaymentsAdminResult.Ok());
        _payments.SetTrialClassPolicyAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<TrialPricingMode>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(PaymentsAdminResult.Ok());
    }

    private void Stored(int hours) =>
        _client.GetAsync(_tenant, Arg.Any<CancellationToken>()).Returns(
            new StudioSettingsDto("Studio", null, null, null, null, "UTC", false, false, CancellationWindowHours: hours));

    private IRenderedComponent<SpaceBookingSettingsBody> RenderBody() =>
        Render<SpaceBookingSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    [Fact]
    public void ShowsTheStudiosStoredWindow()
    {
        Stored(9);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("9", cut.Find(Field).GetAttribute("value")));
    }

    [Fact]
    public void ChangingTheWindow_CommitsInline_ForThisTenant()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.False(cut.Find(Field).HasAttribute("disabled")));

        cut.Find(Field).Change("12");

        cut.WaitForAssertion(() =>
        {
            _client.Received(1).SetCancellationWindowHoursAsync(_tenant, 12, Arg.Any<CancellationToken>());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void NotANumber_ShowsInlineError_NeverCallsTheClient()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.False(cut.Find(Field).HasAttribute("disabled")));

        cut.Find(Field).Change("soon");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        _client.DidNotReceiveWithAnyArgs().SetCancellationWindowHoursAsync(default, default, default);
    }

    [Fact]
    public void RefusedNegativeWindow_ShowsTheError_AndRevertsTheBox()
    {
        Stored(6);
        _client.SetCancellationWindowHoursAsync(_tenant, -3, Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Tenant.InvalidCancellationWindow));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("6", cut.Find(Field).GetAttribute("value")));

        cut.Find(Field).Change("-3");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("6", cut.Find(Field).GetAttribute("value"));
        });
    }

    [Fact]
    public void ZeroIsAValidWindow_CancellableRightUpToTheStart()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.False(cut.Find(Field).HasAttribute("disabled")));

        cut.Find(Field).Change("0");

        cut.WaitForAssertion(() =>
            _client.Received(1).SetCancellationWindowHoursAsync(_tenant, 0, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void WithNoTenant_TheFieldIsDisabled_AndNothingIsQueried()
    {
        var cut = Render<SpaceBookingSettingsBody>();

        Assert.True(cut.Find(Field).HasAttribute("disabled"));
        _client.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public void ARerenderForTheSameTenant_DoesNotReadTheStoredValueAgain()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("4", cut.Find(Field).GetAttribute("value")));

        cut.Render(p => p.Add(c => c.Tenant, _tenant));

        _client.Received(1).GetAsync(_tenant, Arg.Any<CancellationToken>());
    }

    // #6957 — «Час оплати» and «Пробне заняття» moved here from «Біллінг» (PaymentsSettingsBody). The tests below are
    // the ones that used to drive them there, re-pointed at this body.
    private static AngleSharp.Dom.IElement PickerField(IRenderedComponent<SpaceBookingSettingsBody> cut, string label) =>
        cut.FindAll(".op-label").First(l => l.TextContent.Contains(label)).ParentElement!;

    private static void PickChip(AngleSharp.Dom.IElement field, string optionText) =>
        field.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains(optionText)).Click();

    private static AngleSharp.Dom.IElement TrialSaveButton(IRenderedComponent<SpaceBookingSettingsBody> cut) =>
        PickerField(cut, "Trial for newcomers").Closest("section.sbk-grp")!.QuerySelectorAll("button")
            .First(b => b.TextContent.Contains("Save", StringComparison.Ordinal));

    [Fact]
    public void ShowsTheStoredPolicies_AndTheGroupsInOrder()
    {
        Stored(4);
        _payments.GetPaymentTimingPolicyAsync(_tenant.Value, Arg.Any<CancellationToken>()).Returns(PaymentTimingPolicy.Required);
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(
            ["Booking payment", "Trial class for newcomers", "Default class format"],
            cut.FindAll("section.sbk-grp").Select(s => s.GetAttribute("aria-label") ?? string.Empty).ToArray()));
        Assert.Contains("opt-chip--sel", PickerField(cut, "Payment timing").QuerySelectorAll(".opt-chip")
            .First(c => c.TextContent.Contains("Online prepay required")).ClassName);
    }

    [Fact]
    public void PickingAPaymentTiming_CommitsItForThisTenant()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Payment timing"), "Student chooses");

        cut.WaitForAssertion(() => _payments.Received(1)
            .SetPaymentTimingPolicyAsync(_tenant.Value, PaymentTimingPolicy.Optional, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task TrialToggle_Enable_PersistsAFreePolicy()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Trial for newcomers"), "On (free)");
        await cut.InvokeAsync(() => TrialSaveButton(cut).Click());

        cut.WaitForAssertion(() => _payments.Received(1)
            .SetTrialClassPolicyAsync(_tenant.Value, true, TrialPricingMode.Free, null, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task TrialToggle_Disable_TurnsTheOfferOff()
    {
        Stored(4);
        _payments.GetTrialClassPolicyAsync(_tenant.Value, Arg.Any<CancellationToken>())
            .Returns(new TrialClassPolicyResult(true, TrialPricingMode.Free, null));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Trial for newcomers"), "Off");
        await cut.InvokeAsync(() => TrialSaveButton(cut).Click());

        cut.WaitForAssertion(() => _payments.Received(1)
            .SetTrialClassPolicyAsync(_tenant.Value, false, Arg.Any<TrialPricingMode>(), null, Arg.Any<CancellationToken>()));
    }

    // #3643 (Feature B) — Discounted reveals a price field; Save stays disabled until it holds a positive number,
    // and the committed policy carries the price in kopecks.
    [Fact]
    public async Task TrialToggle_Discounted_RevealsPriceField_KeyIsActive_EmptyShowsTheError_AndPersistsThePriceInKopecks()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Trial for newcomers"), "On (discounted price)");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='trial-price']")));
        Assert.False(TrialSaveButton(cut).HasAttribute("disabled"));

        await cut.InvokeAsync(() => TrialSaveButton(cut).Click());
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("input[name='trial-price']").GetAttribute("aria-invalid")));
        await _payments.DidNotReceiveWithAnyArgs().SetTrialClassPolicyAsync(default, default, default, default, default);

        await cut.InvokeAsync(() => cut.Find("input[name='trial-price']").Change("150"));
        await cut.InvokeAsync(() => TrialSaveButton(cut).Click());

        cut.WaitForAssertion(() => _payments.Received(1)
            .SetTrialClassPolicyAsync(_tenant.Value, true, TrialPricingMode.Discounted, 15000, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task ARefusedTrialSave_ShowsAnInlineError()
    {
        Stored(4);
        _payments.SetTrialClassPolicyAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<TrialPricingMode>(), Arg.Any<long?>(), Arg.Any<CancellationToken>())
            .Returns(PaymentsAdminResult.Fail("something.unexpected"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Trial for newcomers"), "On (free)");
        await cut.InvokeAsync(() => TrialSaveButton(cut).Click());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
    }

    // #4545 — both policy handlers UPSERT keyed by tenant, so with no tenant the groups must not render at all.
    // The control is the cancellation field, which is on the page in the same render.
    [Fact]
    public void WithNoTenant_NeitherPolicyGroupRenders_AndNothingIsRead()
    {
        var cut = Render<SpaceBookingSettingsBody>();

        Assert.NotEmpty(cut.FindAll(Field));
        Assert.Empty(cut.FindAll("section.sbk-grp"));
        _payments.DidNotReceiveWithAnyArgs().GetPaymentTimingPolicyAsync(default, default);
        _payments.DidNotReceiveWithAnyArgs().GetTrialClassPolicyAsync(default, default);
    }

    // #6957 / DEC-165 — the format and room link the create form opens with. Pro is asked by the handler at the
    // write, so a refusal must revert the control, say why and offer the way out — never lock the row up front.
    private const string LinkField = "input[name='default-meeting-link']";

    private void StoredDefaults(ClassFormat? format, string? link) =>
        _defaults.GetForStudioAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new ClassDefaults(format, link));

    [Fact]
    public void ShowsTheStoredDefaultFormatAndLink()
    {
        Stored(4);
        StoredDefaults(ClassFormat.Online, "https://meet.example.com/studio-room");
        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("https://meet.example.com/studio-room", cut.Find(LinkField).GetAttribute("value"));
            Assert.Contains("opt-chip--sel", PickerField(cut, "Default class format").QuerySelectorAll(".opt-chip")
                .First(c => c.TextContent.Contains("Online")).ClassName);
        });
    }

    [Fact]
    public void NothingStored_ReadsAsInPerson_WithAnEmptyLink()
    {
        Stored(4);
        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(string.Empty, cut.Find(LinkField).GetAttribute("value") ?? string.Empty);
            Assert.Contains("opt-chip--sel", PickerField(cut, "Default class format").QuerySelectorAll(".opt-chip")
                .First(c => c.TextContent.Contains("Offline")).ClassName);
        });
    }

    [Fact]
    public void PickingOnline_CommitsTheFormatForThisTenant_KeepingTheStoredLink()
    {
        Stored(4);
        StoredDefaults(null, "https://meet.example.com/studio-room");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Default class format"), "Online");

        cut.WaitForAssertion(() => _defaults.Received(1).SetForStudioAsync(
            _tenant, new ClassDefaults(ClassFormat.Online, "https://meet.example.com/studio-room"), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void PickingInPerson_ClearsTheStoredFormat()
    {
        Stored(4);
        StoredDefaults(ClassFormat.Online, null);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Default class format"), "Offline");

        cut.WaitForAssertion(() => _defaults.Received(1).SetForStudioAsync(
            _tenant, new ClassDefaults(null, null), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TypingALink_CommitsItInline()
    {
        Stored(4);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.False(cut.Find(LinkField).HasAttribute("disabled")));

        cut.Find(LinkField).Change("https://meet.example.com/studio-room");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetForStudioAsync(
                _tenant, new ClassDefaults(null, "https://meet.example.com/studio-room"), Arg.Any<CancellationToken>());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void ABadLink_ShowsTheSlotsOwnRefusal_AndRevertsTheBox()
    {
        Stored(4);
        StoredDefaults(null, "https://meet.example.com/studio-room");
        _defaults.SetForStudioAsync(_tenant, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Schedule.MeetingLinkInvalid));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("https://meet.example.com/studio-room", cut.Find(LinkField).GetAttribute("value")));

        cut.Find(LinkField).Change("http://insecure.example.com/room");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("https://meet.example.com/studio-room", cut.Find(LinkField).GetAttribute("value"));
        });
    }

    [Fact]
    public void WithoutPro_TheRefusalCarriesAnUpgradePath_AndTheRowStaysUsable()
    {
        Stored(4);
        _defaults.SetForStudioAsync(_tenant, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Platform.ProRequired));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-label")));

        PickChip(PickerField(cut, "Default class format"), "Online");

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find("section[aria-label='Default class format'] p.flow-inline-message-error");
            Assert.Contains("Pro", message.TextContent);
            Assert.Equal("/admin/settings/billing/plans", message.QuerySelector("a")!.GetAttribute("href"));
            Assert.Contains("opt-chip--sel", PickerField(cut, "Default class format").QuerySelectorAll(".opt-chip")
                .First(c => c.TextContent.Contains("Offline")).ClassName);
            Assert.False(cut.Find(LinkField).HasAttribute("disabled"));
        });
    }

    [Fact]
    public void WithNoTenant_NoDefaultsAreQueried()
    {
        Render<SpaceBookingSettingsBody>();

        _defaults.DidNotReceiveWithAnyArgs().GetForStudioAsync(default, default);
    }
}
