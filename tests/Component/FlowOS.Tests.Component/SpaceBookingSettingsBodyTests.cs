// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared.Settings;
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

    public SpaceBookingSettingsBodyTests() => Services.AddSingleton(_client);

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
}
