// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// DEC-366 — a request with no studio is legal only for a PERSON (`actor:`); a `client:` ref is a studio's CRM row and cannot be addressed without it.
public sealed class NotificationRequestStudioLessTests
{
    private static readonly string Actor = $"actor:{Guid.NewGuid()}";
    private static readonly string Client = $"client:{Guid.NewGuid()}";

    private static NotificationRequest Create(TenantId? tenant, string recipientRef) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, "attendance.class.closed", recipientRef, "occ-1", channelConfigured: true, duplicateRequest: false);

    [Fact]
    public void ANullTenant_WithAnActorRecipient_IsCreated_AndRaisesItsEventWithNoTenant()
    {
        var request = Create(tenant: null, Actor);

        Assert.Null(request.TenantIdOrNull);
        var requested = Assert.IsType<FlowOS.Modules.Notifications.Domain.Events.NotificationRequested>(Assert.Single(request.DomainEvents));
        Assert.Null(requested.TenantId);
    }

    [Fact]
    public void ANullTenant_WithAClientRecipient_IsRefused_WithATypedError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Create(tenant: null, Client));

        Assert.Equal("notification.studio_less_requires_actor_recipient", ex.Message);
    }

    // The controls: the same client ref WITH a studio, and the same actor ref with one, are created — the refusal above is the missing studio.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATenant_WithEitherKindOfRecipient_IsCreated(bool actor)
    {
        var tenant = TenantId.New();

        var request = Create(tenant, actor ? Actor : Client);

        Assert.Equal(tenant, request.TenantIdOrNull);
        Assert.Equal(tenant, request.TenantId);
    }

    [Fact]
    public void ARequestWithNoStudio_RaisesTheDeliveryEventsWithNoTenant()
    {
        var request = Create(tenant: null, Actor);
        request.ClearDomainEvents();

        request.MarkSent("attempt-1", "provider-1", DateTimeOffset.UtcNow);

        var sent = Assert.IsType<FlowOS.Modules.Notifications.Domain.Events.NotificationSent>(Assert.Single(request.DomainEvents));
        Assert.Null(sent.TenantId);
    }
}
