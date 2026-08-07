using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Component;

// #3727 — ConversionLeadCaptured had zero registered IOutboxEventHandler subscribers, so a visitor's
// contact on /bring-flowos was collected and read by nobody. These cover the property that was missing:
// the platform admins actually get emailed, and a missing/empty config or transport failure degrades to
// a logged warning rather than losing the lead's own row or breaking the rest of the outbox batch.
public sealed class ConversionLeadNotificationHandlerTests
{
    private static readonly Guid LeadId = Guid.NewGuid();

    [Fact]
    public async Task HandleAsync_EmailsEveryConfiguredAdmin()
    {
        var sender = new RecordingSender(configured: true);
        var handler = NewHandler(sender, admins: ["admin1@flowos.ua", "admin2@flowos.ua"]);

        await handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(2, sender.Sent.Count);
        Assert.Contains(sender.Sent, m => m.To == "admin1@flowos.ua");
        Assert.Contains(sender.Sent, m => m.To == "admin2@flowos.ua");
        Assert.All(sender.Sent, m =>
        {
            Assert.Contains("Margaret", m.Body);
            Assert.Contains("practitioner@example.com", m.Body);
            Assert.Contains("Lviv", m.Body);
            Assert.Contains("Yoga", m.Body);
        });
    }

    [Fact]
    public async Task HandleAsync_NoDiscipline_StillSends_WithoutThrowing()
    {
        var sender = new RecordingSender(configured: true);
        var handler = NewHandler(sender, admins: ["admin1@flowos.ua"]);

        await handler.HandleAsync(Message(discipline: null), CancellationToken.None);

        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task HandleAsync_NoSmtpConfigured_SendsNothing_WithoutThrowing()
    {
        var sender = new RecordingSender(configured: false);
        var handler = NewHandler(sender, admins: ["admin1@flowos.ua"]);

        await handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task HandleAsync_NoAdminsConfigured_SendsNothing_WithoutThrowing()
    {
        var sender = new RecordingSender(configured: true);
        var handler = NewHandler(sender, admins: []);

        await handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Empty(sender.Sent);
    }

    // One admin's address being permanently refused must not stop the others from being told.
    [Fact]
    public async Task HandleAsync_OneAdminRefusedPermanently_StillEmailsTheRest()
    {
        var sender = new RecordingSender(configured: true) { RefuseRecipient = "bad@flowos.ua" };
        var handler = NewHandler(sender, admins: ["bad@flowos.ua", "good@flowos.ua"]);

        await handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Single(sender.Sent);
        Assert.Equal("good@flowos.ua", sender.Sent[0].To);
    }

    private static ConversionLeadNotificationHandler NewHandler(IEmailSender sender, string[] admins)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(admins.Select((email, i) =>
                new KeyValuePair<string, string?>($"{PlatformAdminSeeder.ConfigurationKey}:{i}", email)))
            .Build();

        return new ConversionLeadNotificationHandler(
            sender, configuration, new FakeLocalizer(), NullLogger<ConversionLeadNotificationHandler>.Instance);
    }

    private static OutboxMessage Message(string? discipline = "Yoga") =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Platform.Domain.Conversion.ConversionLeadCaptured",
            JsonSerializer.Serialize(new
            {
                LeadId = new { Value = LeadId },
                Name = "Margaret",
                Email = new { Value = "practitioner@example.com" },
                City = "Lviv",
                Discipline = discipline,
                SubmittedAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    private sealed class RecordingSender(bool configured) : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public string? RefuseRecipient { get; init; }

        public bool IsConfigured => configured;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (message.To == RefuseRecipient)
                throw new InvalidOperationException("notification.email_address_invalid");

            Sent.Add(message);
            return Task.FromResult(true);
        }
    }

    // Echoes the format arguments back into the value, so a body assertion sees the real content rather
    // than a resource key — same convention as PasswordResetMailerTests/EmailConfirmationMailerTests.
    private sealed class FakeLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Join(" ", arguments));
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
