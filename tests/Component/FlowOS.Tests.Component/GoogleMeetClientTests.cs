// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-406 (#10259) — what the wizard reads and does about the Google Meet link of a class. The paths that call Google (the event with its Meet request, the removal) and the instructor's
// connection are not covered here — their collaborators are concrete classes — and are what the staging walk proves with a real account.
public sealed class GoogleMeetClientTests
{
    private static readonly PlatformActorId Owner = new(Guid.NewGuid());

    private static GoogleMeetClient Build(bool flagOn)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IPractitionerIntegrationRepository>());
        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsGoogleMeetLink) : new OnlyReleaseFlagGate();
        return new GoogleMeetClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate);
    }

    [Fact]
    public async Task WithTheFlagOff_TheChoiceIsHidden_AndNothingIsMade()
    {
        var client = Build(flagOn: false);

        Assert.Equal(GoogleMeetChoice.Hidden, await client.GetChoiceAsync(Owner, CancellationToken.None));

        var start = new DateTimeOffset(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);
        var made = await client.CreateAsync(Owner, Guid.NewGuid(), "Йога", start, start.AddHours(1), CancellationToken.None);
        Assert.Null(made.Created);
        Assert.Equal(GoogleMeetFailure.Unavailable, made.Failure);
    }

    [Fact]
    public async Task WithAnInstructorWhoseGoogleIsNotConnected_TheChoiceIsUnavailable()
    {
        var client = Build(flagOn: true);

        Assert.Equal(GoogleMeetChoice.Unavailable, await client.GetChoiceAsync(Owner, CancellationToken.None));
    }
}
