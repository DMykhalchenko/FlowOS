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

    // D52-X26 (#11364): any type can be switched off for PUSH — also a mandatory one, whose other channels stay on.
    [Fact]
    public async Task SetPlatformNotificationPreference_SwitchingOffThePushOfATransactionalType_IsStored_AndItsEmailStillRefused()
    {
        var repository = new FakePlatformNotificationPreferenceRepository();
        var handler = new SetPlatformNotificationPreferenceHandler(repository);

        var dto = await handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Transactional, NotificationChannel.WebPush, IsEnabled: false, IsMandatory: false),
            CancellationToken.None);

        Assert.False(dto.IsEnabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SetPlatformNotificationPreferenceCommand(
                Actor, Transactional, NotificationChannel.Email, IsEnabled: false, IsMandatory: false),
            CancellationToken.None));
        Assert.Single(await repository.GetByActorAsync(Actor, CancellationToken.None));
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

    // DEC-336 (D42-C2, #7621): «a mandatory one cannot be switched off» — for EVERY mandatory key of the catalogue and every channel, not for the two the fixture
    // above names. The list is the catalogue itself, so a key classified mandatory tomorrow is held to it without anyone remembering to add a case.
    public static IEnumerable<object[]> MandatoryKeys =>
        NotificationTaxonomy.RegisteredKeys.Where(k => !NotificationTaxonomy.Classify(k).IsOptOutable).Order(StringComparer.Ordinal).Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(MandatoryKeys))]
    public async Task EveryMandatoryKey_CannotBeSwitchedOff_OnAnyChannel(string key)
    {
        foreach (var channel in Enum.GetValues<NotificationChannel>())
        {
            var repository = new FakeNotificationPreferenceRepository();

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new SetNotificationPreferenceHandler(repository).HandleAsync(
                new SetNotificationPreferenceCommand(Tenant, Recipient, key, channel, IsEnabled: false, IsMandatory: false),
                CancellationToken.None));

            Assert.Equal("notification.preference_update_denied", ex.Message);
            Assert.Empty(await repository.GetByRecipientAsync(Tenant, Recipient, CancellationToken.None));
        }
    }

    // The control: the loop above runs, and the catalogue still holds both kinds — an empty MemberData would pass the theory vacuously.
    [Fact]
    public void TheCatalogue_HoldsMandatoryAndOptionalKeys_AndTheDecisionsMandatoryFamiliesAreMandatory()
    {
        Assert.NotEmpty(MandatoryKeys);
        Assert.Contains(NotificationTaxonomy.RegisteredKeys, k => NotificationTaxonomy.Classify(k).IsOptOutable);

        // DEC-336: the data (privacy) letters and the Pro subscription's notices to its owner are mandatory.
        var families = NotificationTaxonomy.RegisteredKeys
            .Where(k => k.StartsWith("privacy.", StringComparison.Ordinal) || k.StartsWith("platform.subscription.", StringComparison.Ordinal))
            .ToList();
        Assert.True(families.Count >= 20, $"found {families.Count}");
        Assert.All(families, k => Assert.False(NotificationTaxonomy.Classify(k).IsOptOutable, k));
    }
}
