// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6311 — the teacher's own cancellation-window row on /practitioner/settings → «Бронювання».
public sealed class BookingSettingsBodyTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(SpyPolicyClient policy)
    {
        Services.AddSingleton<IPractitionerBookingPolicyClient>(policy);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<BookingSettingsBody>());
    }

    [Fact]
    public void ShowsTheStoredWindow()
    {
        var cut = RenderBody(new SpyPolicyClient { Hours = 9 });

        cut.WaitForAssertion(() =>
            Assert.Equal("9", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingTheWindow_CommitsInline_ForTheSignedInActor()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("12");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((Actor, 12), policy.LastSet);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void NotANumber_ShowsInlineError_NeverCallsTheClient()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("soon");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(policy.LastSet);
    }

    [Fact]
    public void RefusedNegativeWindow_ShowsTheLocalizedError_AndRevertsTheBox()
    {
        var policy = new SpyPolicyClient { Hours = 6, Reject = true };
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() =>
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));

        cut.Find("input[name='cancellation-window-hours']").Change("-3");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value"));
        });
    }

    private sealed class SpyPolicyClient : IPractitionerBookingPolicyClient
    {
        public int Hours { get; init; } = 4;
        public bool Reject { get; init; }
        public (PlatformActorId Actor, int Hours)? LastSet { get; private set; }

        public Task<int> GetCancellationWindowHoursAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Hours);

        public Task SetCancellationWindowHoursAsync(PlatformActorId actorId, int hours, CancellationToken cancellationToken)
        {
            if (Reject)
                throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.InvalidCancellationWindow);
            LastSet = (actorId, hours);
            return Task.CompletedTask;
        }
    }
}
