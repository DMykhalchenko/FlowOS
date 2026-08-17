using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3665 — a password-based registration created FlowOSUser with EmailConfirmed = false and nothing ever
// set it: the receiver (/account/confirm-email → HandleVerifyEmail) worked correctly, but no sender ever
// generated a token or called it. Same shape as #3640's PasswordResetMailerTests — the property that was
// missing (a real transport reached, and a failure to reach it reported truthfully), not the class itself.
public sealed class EmailConfirmationMailerTests
{
    private const string Email = "newcomer@example.com";
    private const string UserId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
    private const string Token = "CfDJ8Nfi/token+with/url unsafe=chars";

    [Fact]
    public async Task Send_HandsTheTransportAnAbsoluteLink_ForTheRequestsOwnOrigin()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        var sent = await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua", CancellationToken.None);

        Assert.True(sent);
        var message = Assert.Single(sender.Sent);
        Assert.Equal(Email, message.To);

        // Absolute, carries both userId and token — HandleVerifyEmail reads both from the query string.
        // The token is URL-escaped: Identity's tokens routinely contain '+' and '/', which arrive as a
        // space and a path separator if pasted in raw.
        Assert.Contains($"https://syntez.flowos.ua/account/confirm-email?userId={UserId}&token=", message.Body);
        Assert.Contains(Uri.EscapeDataString(Token), message.Body);
        Assert.DoesNotContain(Token, message.Body);
    }

    [Fact]
    public async Task Send_TrimsATrailingSlashOnTheOrigin_RatherThanDoublingIt()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua/", CancellationToken.None);

        Assert.Contains("https://syntez.flowos.ua/account/confirm-email", Assert.Single(sender.Sent).Body);
    }

    // The case #3665 was about: an unconfigured channel must not look like a working one, and registration
    // (the caller) must not fail because of it — this mailer only reports; it never throws.
    [Fact]
    public async Task Send_WithNoSmtpHostConfigured_ReportsFailure_AndDoesNotPretendToSend()
    {
        var sender = new RecordingSender(configured: false);
        var mailer = NewMailer(sender);

        var sent = await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua", CancellationToken.None);

        Assert.False(sent);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task Send_WhenTheTransportReportsATransientFailure_ReportsFailure()
    {
        var sender = new RecordingSender(configured: true) { Result = false };
        var mailer = NewMailer(sender);

        Assert.False(await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua", CancellationToken.None));
    }

    [Fact]
    public async Task Send_WhenTheTransportRefusesPermanently_ReportsFailure_WithoutThrowing()
    {
        var sender = new RecordingSender(configured: true)
        {
            Throw = new InvalidOperationException("notification.email_address_invalid"),
        };
        var mailer = NewMailer(sender);

        Assert.False(await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua", CancellationToken.None));
    }

    // #4124 — the КЛЮЧ letter, same wiring as PasswordResetMailer's. A real composer for the same reason:
    // a stub answering null passes every assertion a mailer that never composes one would.
    [Fact]
    public async Task Send_CarriesTheKeyLetterAsTheHtmlAlternative()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        await mailer.SendAsync(Email, UserId, Token, "https://syntez.flowos.ua", CancellationToken.None);

        var message = Assert.Single(sender.Sent);
        Assert.NotNull(message.HtmlBody);
        Assert.Contains(">Key<", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("/account/confirm-email?userId=", message.HtmlBody, StringComparison.Ordinal);

        // The plain-text alternative keeps the link inline, for a client that renders no HTML.
        Assert.Contains("/account/confirm-email?userId=", message.Body, StringComparison.Ordinal);
    }

    private static IEmailConfirmationMailer NewMailer(IEmailSender sender) =>
        new EmailConfirmationMailer(
            sender, new FakeLocalizer(), TestEmailLetterComposer.Create(),
            NullLogger<EmailConfirmationMailer>.Instance);

    private sealed class RecordingSender(bool configured) : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public bool Result { get; init; } = true;
        public Exception? Throw { get; init; }

        public bool IsConfigured => configured;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (Throw is not null)
                throw Throw;

            Sent.Add(message);
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, $"{name}|{string.Join(",", arguments)}");
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
