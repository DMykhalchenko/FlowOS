// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// Audit #8612, Stage 4 — notification.not_found in the three Mark* handlers, asserted by key. The lookup is by (id, tenant): the "another
// tenant" cases are the tenant-isolation check — a studio's mark must not reach another studio's row, must answer exactly like a missing
// one, and must leave the row as it was.
public sealed class MarkNotificationNotFoundTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(FakeNotificationRepository Repository, NotificationRequest Row)> AStudiosRequestAsync()
    {
        var repository = new FakeNotificationRepository();
        var row = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.confirmed", $"client:{Guid.NewGuid()}", "booking:nf-1",
            channelConfigured: true, duplicateRequest: false);
        Assert.True(await repository.TryAddAsync(row, CancellationToken.None));
        return (repository, row);
    }

    private static async Task AssertUntouchedAsync(FakeNotificationRepository repository, NotificationRequest row)
    {
        var stored = await repository.FindAsync(row.Id, row.TenantIdOrNull, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(NotificationDeliveryStatus.Requested, stored.Status);
        Assert.Equal(0, stored.RetryCount);
        Assert.Null(stored.ProviderMessageId);
    }

    [Fact]
    public async Task MarkSent_ForAnUnknownId_ThrowsStableErrorCode()
    {
        var handler = new MarkNotificationSentHandler(new FakeNotificationRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MarkNotificationSentCommand(NotificationId.New(), TenantId.New(), "a-1", "p-1", Now), CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
    }

    [Fact]
    public async Task MarkFailed_ForAnUnknownId_ThrowsStableErrorCode()
    {
        var handler = new MarkNotificationFailedHandler(new FakeNotificationRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MarkNotificationFailedCommand(NotificationId.New(), TenantId.New(), "a-1", "email.smtp_error", Now, WillRetry: true),
            CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
    }

    [Fact]
    public async Task MarkUndeliverable_ForAnUnknownId_ThrowsStableErrorCode()
    {
        var handler = new MarkNotificationUndeliverableHandler(new FakeNotificationRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MarkNotificationUndeliverableCommand(NotificationId.New(), TenantId.New(), "a-1", "recipient_has_no_email", Now),
            CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
    }

    [Fact]
    public async Task MarkSent_UnderAnotherTenant_IsNotFound_AndTheRowIsUntouched()
    {
        var (repository, row) = await AStudiosRequestAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkNotificationSentHandler(repository).HandleAsync(
            new MarkNotificationSentCommand(row.Id, TenantId.New(), "a-1", "p-1", Now), CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
        await AssertUntouchedAsync(repository, row);
    }

    [Fact]
    public async Task MarkFailed_UnderAnotherTenant_IsNotFound_AndTheRowIsUntouched()
    {
        var (repository, row) = await AStudiosRequestAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkNotificationFailedHandler(repository).HandleAsync(
            new MarkNotificationFailedCommand(row.Id, TenantId.New(), "a-1", "email.smtp_error", Now, WillRetry: true),
            CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
        await AssertUntouchedAsync(repository, row);
    }

    [Fact]
    public async Task MarkUndeliverable_UnderAnotherTenant_IsNotFound_AndTheRowIsUntouched()
    {
        var (repository, row) = await AStudiosRequestAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkNotificationUndeliverableHandler(repository).HandleAsync(
            new MarkNotificationUndeliverableCommand(row.Id, TenantId.New(), "a-1", "recipient_has_no_email", Now), CancellationToken.None));

        Assert.Equal("notification.not_found", ex.Message);
        await AssertUntouchedAsync(repository, row);
    }

    // Control: the same commands under the OWNING tenant reach the row, so "not found" above is about the tenant and not a broken fixture.
    [Fact]
    public async Task Control_MarkSent_UnderTheOwningTenant_ReachesTheRow()
    {
        var (repository, row) = await AStudiosRequestAsync();

        var changed = await new MarkNotificationSentHandler(repository).HandleAsync(
            new MarkNotificationSentCommand(row.Id, row.TenantIdOrNull, "a-1", "p-1", Now), CancellationToken.None);

        Assert.True(changed);
        Assert.Equal(NotificationDeliveryStatus.Sent, (await repository.FindAsync(row.Id, row.TenantIdOrNull, CancellationToken.None))!.Status);
    }
}
