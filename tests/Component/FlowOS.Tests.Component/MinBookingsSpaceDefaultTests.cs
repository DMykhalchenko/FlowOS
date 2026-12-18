// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;
using Domain = FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// D52-B1 (#10300), layer 4 — the space's default of «cancel if too few bookings» (board PoliciesMinBookings): where it is set («Заняття й політики»),
// and how a new class takes it. The test context runs the default (English) resource.
public sealed class MinBookingsSpaceDefaultTests : FlowOSTestContext
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly IStudioSettingsClient _client = Substitute.For<IStudioSettingsClient>();
    private readonly IPaymentProviderConnectionsClient _payments = Substitute.For<IPaymentProviderConnectionsClient>();
    private readonly IClassDefaultsClient _defaults = Substitute.For<IClassDefaultsClient>();

    public MinBookingsSpaceDefaultTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_payments);
        Services.AddSingleton(_defaults);
        _defaults.GetForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(ClassDefaults.None);
        _payments.GetPaymentTimingPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(PaymentTimingPolicy.Off);
        _payments.GetTrialClassPolicyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TrialClassPolicyResult.Disabled);
    }

    private void FlagOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingMinBookingsCancel));

    private IRenderedComponent<SpaceBookingSettingsBody> RenderBody() =>
        Render<SpaceBookingSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    private void Stored(Domain.MinBookingsRule rule) =>
        _defaults.GetForStudioAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new ClassDefaults(null, null, rule));

    [Fact]
    public void PlatformsHoursList_IsTheSchedulingOne()
    {
        Assert.Equal(Domain.MinBookingsRule.AllowedHours, Tenant.MinBookingsAllowedHours);
    }

    [Fact]
    public void TheGroup_IsNotDrawn_WhileTheFlagIsOff()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.False(cut.Find("input[name='cancellation-window-hours']").HasAttribute("disabled")));
        Assert.Empty(cut.FindAll(".sbk-mb"));
    }

    private const string Mode = "[data-testid='low-attendance-mode']";
    private const string CancelHours = "[data-testid='cancel-hours']";

    private static string Chosen(IRenderedComponent<SpaceBookingSettingsBody> cut) => cut.Find(Mode + " .seg-on").TextContent.Trim();

    [Fact]
    public void TheGroup_ShowsTheStoredCancelRule()
    {
        FlagOn();
        Stored(new Domain.MinBookingsRule(4, 12));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Cancel", Chosen(cut));
            Assert.Contains("4", cut.Find(".sbk-mb-row[role='group']").TextContent);
            Assert.Equal("12", cut.Find(CancelHours + " .seg-on").TextContent.Trim());
        });
    }

    [Fact]
    public void TheGroup_ShowsTheStoredReminder_AndItsHours_NotTheCancelHours()
    {
        FlagOn();
        _defaults.GetForStudioAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new ClassDefaults(null, null, null, 12, 5));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Remind", Chosen(cut));
            Assert.Contains("5", cut.Find(".sbk-mb-row[role='group']").TextContent);
            Assert.Equal("12", cut.Find(LowAttendanceRow + " .seg-on").TextContent.Trim());
            Assert.Empty(cut.FindAll(CancelHours));
        });
    }

    [Fact]
    public void WithNothingStored_NothingIsChosen_AndNoRowsShow()
    {
        FlagOn();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("Nothing", Chosen(cut)));
        Assert.Empty(cut.FindAll(".sbk-mb .flow-stepper"));
        Assert.Empty(cut.FindAll(CancelHours));
        Assert.Empty(cut.FindAll(LowAttendanceRow));
        Assert.Equal(["Nothing", "Remind", "Cancel"], cut.FindAll(Mode + " .seg-item").Select(i => i.TextContent.Trim()));
    }

    private static void Choose(IRenderedComponent<SpaceBookingSettingsBody> cut, string label) =>
        cut.FindAll(Mode + " .seg-item").First(i => i.TextContent.Trim() == label).Click();

    [Fact]
    public void ChoosingCancel_SavesTheDefaultRule_ForThisTenant()
    {
        FlagOn();
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(Mode + " .seg-item")));

        Choose(cut, "Cancel");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, new Domain.MinBookingsRule(1, 3), null, Arg.Any<CancellationToken>());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void ChoosingRemind_SavesOnlyTheReminder_AndDropsTheCancelRule()
    {
        FlagOn();
        Stored(new Domain.MinBookingsRule(3, 6));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("Cancel", Chosen(cut)));

        Choose(cut, "Remind");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, null, 3, Arg.Any<CancellationToken>());
            Assert.Equal("Remind", Chosen(cut));
            Assert.Empty(cut.FindAll(CancelHours));
            Assert.NotEmpty(cut.FindAll(LowAttendanceRow));
        });
    }

    [Fact]
    public void TheStepperAndTheHours_SaveEachChange()
    {
        FlagOn();
        Stored(new Domain.MinBookingsRule(3, 3));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sbk-mb .flow-stepper__key")));

        cut.FindAll(".sbk-mb .flow-stepper__key")[1].Click();
        cut.WaitForAssertion(() => _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, new Domain.MinBookingsRule(4, 3), null, Arg.Any<CancellationToken>()));

        cut.FindAll(CancelHours + " .seg-item").First(i => i.TextContent.Trim() == "24").Click();
        cut.WaitForAssertion(() => _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, new Domain.MinBookingsRule(4, 24), null, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TheReminderStepper_SavesTheMinimum_AsTheReminder()
    {
        FlagOn();
        _defaults.GetForStudioAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new ClassDefaults(null, null, null, 6, 2));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sbk-mb .flow-stepper__key")));

        cut.FindAll(".sbk-mb .flow-stepper__key")[1].Click();

        cut.WaitForAssertion(() => _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, null, 3, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ChoosingNothing_ClearsTheDefault()
    {
        FlagOn();
        Stored(new Domain.MinBookingsRule(3, 6));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("Cancel", Chosen(cut)));

        Choose(cut, "Nothing");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetLowAttendanceRuleForStudioAsync(_tenant, null, null, Arg.Any<CancellationToken>());
            Assert.Equal("Nothing", Chosen(cut));
        });
    }

    [Fact]
    public void ARefusedWrite_LeavesTheControlAtWhatIsStored_AndSaysSo()
    {
        FlagOn();
        _defaults.SetLowAttendanceRuleForStudioAsync(Arg.Any<TenantId>(), Arg.Any<Domain.MinBookingsRule?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("schedule.min_bookings_invalid"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(Mode + " .seg-item")));

        Choose(cut, "Cancel");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("Nothing", Chosen(cut));
        });
    }

    private void StoredHours(int hours) =>
        _defaults.GetForStudioAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new ClassDefaults(null, null, null, hours, 2));

    private const string LowAttendanceRow = "[data-testid='low-attendance-hours']";

    [Fact]
    public void TheReminderHours_AreNotDrawn_WhileTheFlagIsOff()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.False(cut.Find("input[name='cancellation-window-hours']").HasAttribute("disabled")));
        Assert.Empty(cut.FindAll(LowAttendanceRow));
    }

    [Fact]
    public void TheReminderHours_StartAtSix_AndShowTheStoredOnes()
    {
        FlagOn();
        StoredHours(6);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("6", cut.Find(LowAttendanceRow + " .seg-on").TextContent.Trim()));
        Assert.Equal(["3", "6", "12", "24"], cut.FindAll(LowAttendanceRow + " .seg-item").Select(i => i.TextContent.Trim()));

        StoredHours(24);
        var stored = RenderBody();
        stored.WaitForAssertion(() => Assert.Equal("24", stored.Find(LowAttendanceRow + " .seg-on").TextContent.Trim()));
    }

    [Fact]
    public void TheReminderHours_AreOnlyDrawnWithTheReminder()
    {
        FlagOn();
        Stored(new Domain.MinBookingsRule(3, 3));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("Cancel", Chosen(cut)));
        Assert.Empty(cut.FindAll(LowAttendanceRow));
    }

    [Fact]
    public void ChoosingReminderHours_SavesThemForThisSpace_AtOnce()
    {
        FlagOn();
        StoredHours(6);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(LowAttendanceRow + " .seg-item")));

        cut.FindAll(LowAttendanceRow + " .seg-item").First(i => i.TextContent.Trim() == "12").Click();

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetLowAttendanceHoursForStudioAsync(_tenant, 12, Arg.Any<CancellationToken>());
            Assert.Equal("12", cut.Find(LowAttendanceRow + " .seg-on").TextContent.Trim());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void TheChosenReminderHours_DoNotRewriteTheMinBookingsRule()
    {
        FlagOn();
        StoredHours(6);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(LowAttendanceRow + " .seg-item")));

        cut.FindAll(LowAttendanceRow + " .seg-item").First(i => i.TextContent.Trim() == "3").Click();

        cut.WaitForAssertion(() => _defaults.Received(1).SetLowAttendanceHoursForStudioAsync(_tenant, 3, Arg.Any<CancellationToken>()));
        _defaults.DidNotReceiveWithAnyArgs().SetLowAttendanceRuleForStudioAsync(default, default, default, default);
    }

    [Fact]
    public void ARefusedReminderHours_LeaveTheControlAtWhatIsStored_AndSaySo()
    {
        FlagOn();
        StoredHours(6);
        _defaults.SetLowAttendanceHoursForStudioAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("tenant.invalid_low_attendance_hours"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(LowAttendanceRow + " .seg-item")));

        cut.FindAll(LowAttendanceRow + " .seg-item").First(i => i.TextContent.Trim() == "24").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("6", cut.Find(LowAttendanceRow + " .seg-on").TextContent.Trim());
        });
    }

    [Fact]
    public void TheDefault_RisesAgain_WhenALargerHallsSeatsArriveAfterIt()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 11, 13, 12, 0, 0));
        model.Seats = 2;

        model.ApplyMinBookingsDefault(new Domain.MinBookingsRule(5, 6));
        Assert.Equal(2, model.MinBookings);

        model.Seats = 20;
        Assert.Equal(5, model.MinBookings);
        Assert.True(model.MinBookingsOn);
        Assert.Equal(6, model.MinBookingsHours);
    }

    [Fact]
    public void AMinimumThePersonSets_NoLongerFollowsTheDefault()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 11, 13, 12, 0, 0));
        model.Seats = 2;
        model.ApplyMinBookingsDefault(new Domain.MinBookingsRule(5, 6));

        model.MinBookings = 1;
        model.Seats = 20;

        Assert.Equal(1, model.MinBookings);
    }
}
