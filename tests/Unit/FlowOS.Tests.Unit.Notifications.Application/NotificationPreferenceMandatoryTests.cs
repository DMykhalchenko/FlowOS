// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

public sealed class NotificationPreferenceMandatoryTests
{
    private const string Transactional = "booking.confirmed";
    private const string Operational = "booking.host_notified";
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private const string Recipient = "client:abc";

    [Fact]
    public void Fixture_TypesHaveTheClassificationTheTestsAssume()
    {
        Assert.False(NotificationTaxonomy.Classify(Transactional).IsOptOutable);
        Assert.True(NotificationTaxonomy.Classify(Operational).IsOptOutable);
    }

    [Fact]
    public async Task SetNotificationPreference_OptingOutOfATransactionalType_IsRefused_WhateverTheCallerFlagSays()
    {
        var repository = new FakeNotificationPreferenceRepository();
        var handler = new SetNotificationPreferenceHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Transactional, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None));

        Assert.Equal("notification.preference_update_denied", ex.Message);
        Assert.Empty(await repository.GetByRecipientAsync(Tenant, Recipient, CancellationToken.None));
    }

    [Fact]
    public async Task SetNotificationPreference_DisablingAStoredTransactionalRow_IsRefused_AndTheRowStaysEnabled()
    {
        var repository = new FakeNotificationPreferenceRepository();
        var handler = new SetNotificationPreferenceHandler(repository);
        await handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Transactional, NotificationChannel.Email, IsEnabled: true, IsMandatory: false),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Transactional, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None));

        var stored = Assert.Single(await repository.GetByRecipientAsync(Tenant, Recipient, CancellationToken.None));
        Assert.True(stored.IsEnabled);
    }

    [Fact]
    public async Task SetNotificationPreference_EnablingATransactionalType_IsAllowed()
    {
        var handler = new SetNotificationPreferenceHandler(new FakeNotificationPreferenceRepository());

        var dto = await handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Transactional, NotificationChannel.Email, IsEnabled: true, IsMandatory: false),
            CancellationToken.None);

        Assert.True(dto.IsEnabled);
    }

    [Fact]
    public async Task Control_SetNotificationPreference_OptingOutOfAnOperationalType_IsStored()
    {
        var repository = new FakeNotificationPreferenceRepository();
        var handler = new SetNotificationPreferenceHandler(repository);

        var dto = await handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Operational, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None);

        Assert.False(dto.IsEnabled);
        Assert.Single(await repository.GetByRecipientAsync(Tenant, Recipient, CancellationToken.None));
    }

    [Fact]
    public async Task Control_SetNotificationPreference_CallerFlagStillRestrictsAnOperationalType()
    {
        var handler = new SetNotificationPreferenceHandler(new FakeNotificationPreferenceRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetNotificationPreferenceCommand(
                Tenant, Recipient, Operational, NotificationChannel.Email, IsEnabled: false, IsMandatory: true),
            CancellationToken.None));

        Assert.Equal("notification.preference_update_denied", ex.Message);
    }

    [Fact]
    public async Task SetPlatformNotificationPreference_OptingOutOfATransactionalType_IsRefused_WhateverTheCallerFlagSays()
    {
        var repository = new FakePlatformNotificationPreferenceRepository();
        var handler = new SetPlatformNotificationPreferenceHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Transactional, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None));

        Assert.Equal("notification.preference_update_denied", ex.Message);
        Assert.Empty(await repository.GetByActorAsync(Actor, CancellationToken.None));
    }

    [Fact]
    public async Task SetPlatformNotificationPreference_DisablingAStoredTransactionalRow_IsRefused_AndTheRowStaysEnabled()
    {
        var repository = new FakePlatformNotificationPreferenceRepository();
        var handler = new SetPlatformNotificationPreferenceHandler(repository);
        await handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Transactional, NotificationChannel.Email, IsEnabled: true, IsMandatory: false),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Transactional, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None));

        var stored = Assert.Single(await repository.GetByActorAsync(Actor, CancellationToken.None));
        Assert.True(stored.IsEnabled);
    }

    [Fact]
    public async Task Control_SetPlatformNotificationPreference_OptingOutOfAnOperationalType_IsStored()
    {
        var repository = new FakePlatformNotificationPreferenceRepository();
        var handler = new SetPlatformNotificationPreferenceHandler(repository);

        var dto = await handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Operational, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None);

        Assert.False(dto.IsEnabled);
        Assert.Single(await repository.GetByActorAsync(Actor, CancellationToken.None));
    }
}
