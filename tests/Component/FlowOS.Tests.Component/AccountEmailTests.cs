// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.Letter;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12190 (owner 05.12) — a letter to an account goes to its CONFIRMED address only. The exception, the letter of the very action in which
// the person typed the address, is the address captured on the request, which wins before the account is ever read.
public sealed class AccountEmailTests
{
    private const string Address = "olena@example.com";

    public static TheoryData<string, string?> Kinds => new()
    {
        // kind, the address a letter goes to
        { "email-key", Address },
        { "phone-key-confirmed-address", Address },
        { "phone-key-unconfirmed-address", null },
        { "telegram-key-unconfirmed-address", null },
        { "no-address", null },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ALetterToAnAccount_GoesToItsConfirmedAddressOnly(string kind, string? expected)
    {
        var account = Account(kind);

        Assert.Equal(expected, await AccountEmail.ConfirmedAsync(Users(account), account.Id));
    }

    [Fact]
    public async Task NoAccount_NoAddress()
    {
        Assert.Null(await AccountEmail.ConfirmedAsync(Users(null), Guid.NewGuid()));
    }

    [Fact]
    public async Task TheWorker_SendsNothingToAnAddressNeverConfirmed_AndMarksTheRowUndeliverable()
    {
        var account = Account("phone-key-unconfirmed-address");
        var notification = ARequest(account.Id, captured: null);

        var sender = await RunAsync(notification, account);

        Assert.Equal(0, sender.Sent);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
    }

    [Fact]
    public async Task TheWorker_SendsToAConfirmedAddress()
    {
        var account = Account("phone-key-confirmed-address");
        var notification = ARequest(account.Id, captured: null);

        var sender = await RunAsync(notification, account);

        Assert.Equal(Address, sender.Last?.To);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
    }

    // The owner's exception: the address the person typed in this very action is captured on the request and is written to.
    [Fact]
    public async Task TheWorker_StillSendsToTheAddressCapturedOnTheRequest_WhateverTheAccountSays()
    {
        var account = Account("phone-key-unconfirmed-address");
        var notification = ARequest(account.Id, captured: "typed@example.com");

        var sender = await RunAsync(notification, account);

        Assert.Equal("typed@example.com", sender.Last?.To);
    }

    private static FlowOSUser Account(string kind)
    {
        switch (kind)
        {
            case "email-key":
                return FlowOSUser.CreateEmailKeyedUser(Address);
            case "telegram-key-unconfirmed-address":
                var telegram = FlowOSUser.CreateTelegramKeyedUser(424242);
                telegram.Email = Address;
                return telegram;
            default:
                var phone = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567"));
                if (kind != "no-address")
                {
                    phone.Email = Address;
                    phone.EmailConfirmed = kind == "phone-key-confirmed-address";
                }
                return phone;
        }
    }

    private static UserManager<FlowOSUser> Users(FlowOSUser? account)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(account);
        return users;
    }

    private static NotificationRequest ARequest(Guid actor, string? captured)
    {
        var parameters = captured is null ? null : new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = captured };
        return NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "attendance.class.closed", $"actor:{actor}", $"corr-{Guid.NewGuid():N}",
            channelConfigured: true, duplicateRequest: false, parameters: parameters);
    }

    private static async Task<OkSender> RunAsync(NotificationRequest notification, FlowOSUser account)
    {
        var repository = Substitute.For<INotificationRepository>();
        repository.FindAsync(notification.Id, Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(notification);
        var templates = Substitute.For<IEmailTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>()).Returns(("Subject", "Body"));

        using var services = new ServiceCollection()
            .AddSingleton(new MarkNotificationSentHandler(repository))
            .AddSingleton(new MarkNotificationFailedHandler(repository))
            .AddSingleton(new MarkNotificationUndeliverableHandler(repository))
            .AddSingleton(templates)
            .AddSingleton<IEmailLetterComposer>(new NoLetterComposer())
            .AddSingleton(Options.Create(new EmailOptions()))
            .AddSingleton(Users(account))
            .BuildServiceProvider();
        var sender = new OkSender();

        await EmailNotificationDispatchWorker.ProcessOneAsync(notification, services, sender, NullLogger.Instance, CancellationToken.None);
        return sender;
    }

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

        public EmailMessage? Last { get; private set; }

        public bool IsConfigured => true;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent++;
            Last = message;
            return Task.FromResult(true);
        }
    }
}
