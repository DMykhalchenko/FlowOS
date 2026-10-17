// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-366 / the studio-less notifications chain, slice (d) — the e-mail worker delivers a request with no studio. The address of an `actor:` recipient
// comes from the row itself here (captured at request time), so no account store is involved; what the test exercises is that resolve → render → send →
// mark never touch the throwing tenant view. The request WITH a tenant beside it is the control.
public sealed class EmailNotificationDispatchWorkerStudioLessTests
{
    private const string Address = "teacher@example.com";

    // A hand-written stub, as DigestDispatchWorkerTests does: NSubstitute cannot proxy the internal composer interface.
    private sealed class NoLetterComposer : IEmailLetterComposer
    {
        public string? Compose(
            string templateKey, string subject, string body,
            IReadOnlyDictionary<string, string>? parameters = null,
            string? absoluteLink = null, string? callToActionText = null, string? origin = null) => null;

        public string? ComposeDigest(string subject, string header, IReadOnlyList<EmailLetterDigestItem> items) => null;
    }

    private sealed class OkSender : IEmailSender
    {
        public int Sent { get; private set; }

        public bool IsConfigured => true;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent++;
            return Task.FromResult(true);
        }
    }

    private static NotificationRequest ARequest(TenantId? tenant) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, "attendance.class.closed", $"actor:{Guid.NewGuid()}", $"corr-{Guid.NewGuid():N}",
            channelConfigured: true, duplicateRequest: false,
            parameters: new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = Address });

    private static async Task<(bool Delivered, int Sent)> RunAsync(NotificationRequest notification)
    {
        var repository = Substitute.For<INotificationRepository>();
        repository.FindAsync(notification.Id, Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(notification);
        repository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var templates = Substitute.For<IEmailTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>()).Returns(("Subject", "Body"));
        IEmailLetterComposer letters = new NoLetterComposer();

        var services = new ServiceCollection()
            .AddSingleton(new MarkNotificationSentHandler(repository))
            .AddSingleton(new MarkNotificationFailedHandler(repository))
            .AddSingleton(new MarkNotificationUndeliverableHandler(repository))
            .AddSingleton(templates)
            .AddSingleton(letters)
            .AddSingleton(Options.Create(new EmailOptions()))
            .BuildServiceProvider();
        var sender = new OkSender();

        var delivered = await EmailNotificationDispatchWorker.ProcessOneAsync(
            notification, services, sender, NullLogger.Instance, CancellationToken.None);

        return (delivered, sender.Sent);
    }

    [Fact]
    public async Task ARequestWithNoStudio_IsSentAndMarkedSent()
    {
        var notification = ARequest(tenant: null);

        var (delivered, sent) = await RunAsync(notification);

        Assert.True(delivered);
        Assert.Equal(1, sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Null(notification.TenantIdOrNull);
    }

    [Fact]
    public async Task ARequestWithAStudio_IsSentAndMarkedSent_ThroughTheSamePath()
    {
        var notification = ARequest(TenantId.New());

        var (delivered, sent) = await RunAsync(notification);

        Assert.True(delivered);
        Assert.Equal(1, sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
    }
}
