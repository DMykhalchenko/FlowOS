// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4399) — the read side of Settings' Google
// Calendar connect/status/disconnect UI.
public sealed class GetPractitionerIntegrationStatusHandlerTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    [Fact]
    public async Task NoIntegrationRecord_ReportsDisconnected()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var handler = new GetPractitionerIntegrationStatusHandler(repository);

        var dto = await handler.HandleAsync(
            new GetPractitionerIntegrationStatusQuery(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, dto.Status);
        Assert.Null(dto.UpdatedAtUtc);
    }

    [Fact]
    public async Task ConnectingIntegration_ReportsConnecting()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new GetPractitionerIntegrationStatusHandler(repository);
        var dto = await handler.HandleAsync(
            new GetPractitionerIntegrationStatusQuery(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Connecting, dto.Status);
        Assert.NotNull(dto.UpdatedAtUtc);
    }

    // #4746 — the reason MarkDegraded recorded must reach the read side, or Settings has no way to tell
    // "reconnect required" from "Google is down".
    [Fact]
    public async Task DegradedIntegration_ReportsItsDegradeReason()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        integration.MarkConnected(OAuthCredential.From("ciphertext"));
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.RefreshFailed);
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new GetPractitionerIntegrationStatusHandler(repository);
        var dto = await handler.HandleAsync(
            new GetPractitionerIntegrationStatusQuery(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Degraded, dto.Status);
        Assert.Equal(IntegrationFailureReason.RefreshFailed, dto.DegradeReason);
    }

    [Fact]
    public async Task FailedIntegration_ReportsFailed_NotDisconnected()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new GetPractitionerIntegrationStatusHandler(repository);
        var dto = await handler.HandleAsync(
            new GetPractitionerIntegrationStatusQuery(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Failed, dto.Status);
    }

    // A different actor's integration must never leak into this actor's status read — the aggregate is
    // platform-scoped by (ActorId, Provider), and FindAsync is the enforcement point.
    [Fact]
    public async Task AnotherActorsIntegration_DoesNotLeakAsConnected()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var otherActor = new PlatformActorId(Guid.NewGuid());
        var otherIntegration = PractitionerIntegration.Create(otherActor, PractitionerIntegrationProvider.GoogleCalendar);
        otherIntegration.InitiateOAuth();
        otherIntegration.MarkConnected(OAuthCredential.From("ciphertext"));
        await repository.AddAsync(otherIntegration, CancellationToken.None);

        var handler = new GetPractitionerIntegrationStatusHandler(repository);
        var dto = await handler.HandleAsync(
            new GetPractitionerIntegrationStatusQuery(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, dto.Status);
    }
}
