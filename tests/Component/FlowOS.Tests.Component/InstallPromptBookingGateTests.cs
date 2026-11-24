// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7543 (DEC-299 / D33): the install sheet is offered after the first booking and never at the first sign-in. InstallPrompt signals engagement to install-prompt.js
// only on the second in-app navigation AND only when the person has a booking.
public sealed class InstallPromptBookingGateTests : FlowOSTestContext
{
    private sealed class BookedClient(bool booked) : IStudentBookingClient
    {
        public int Asked { get; private set; }

        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(booked);
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAs(BookedClient client)
    {
        Services.AddScoped<IStudentBookingClient>(_ => client);
        var identity = new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test");
        var state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p.Add(c => c.Value, state).AddChildContent<InstallPrompt>());
    }

    private void Navigate(string path) => Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{path}");

    [Fact]
    public void ThePersonHasBooked_TheSecondNavigationSignalsEngagement()
    {
        JSInterop.SetupVoid("flowosInstallPrompt.notifyEngagement");
        var client = new BookedClient(booked: true);
        RenderAs(client);

        Navigate("/me/feed");
        Navigate("/me/account");

        JSInterop.VerifyInvoke("flowosInstallPrompt.notifyEngagement", 1);
        Assert.Equal(1, client.Asked);

        // A THIRD navigation must not signal again — once per circuit, not once per navigation past the threshold.
        Navigate("/me/feed?group=payments");
        JSInterop.VerifyInvoke("flowosInstallPrompt.notifyEngagement", 1);
        Assert.Equal(1, client.Asked);
    }

    [Fact]
    public void ThePersonHasNeverBooked_NoNavigationSignalsEngagement()
    {
        JSInterop.SetupVoid("flowosInstallPrompt.notifyEngagement");
        var client = new BookedClient(booked: false);
        RenderAs(client);

        Navigate("/me/feed");
        Navigate("/me/account");
        Navigate("/me/feed?group=payments");

        Assert.Equal(1, client.Asked);
        Assert.Empty(JSInterop.Invocations["flowosInstallPrompt.notifyEngagement"]);
    }

    [Fact]
    public void TheFirstNavigationAlone_AsksNothingAndSignalsNothing()
    {
        JSInterop.SetupVoid("flowosInstallPrompt.notifyEngagement");
        var client = new BookedClient(booked: true);
        RenderAs(client);

        Navigate("/me/feed");

        Assert.Equal(0, client.Asked);
        Assert.Empty(JSInterop.Invocations["flowosInstallPrompt.notifyEngagement"]);
    }
}
