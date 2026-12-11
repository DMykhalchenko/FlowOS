using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3640 — password reset was wired to a no-op mailer that logged the link and reported success, so a
// studio client who forgot their password had no way back into their account and the page told them a
// link was on its way. These cover the property that was missing rather than the class that replaced it:
// the reset actually reaches a transport, and when it cannot, the caller is told so.
public sealed class PasswordResetMailerTests
{
    private const string Email = "student@example.com";
    private const string Token = "CfDJ8Nfi/token+with/url unsafe=chars";

    [Fact]
    public async Task Send_HandsTheTransportAnAbsoluteLink_ForTheRequestsOwnOrigin()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        var sent = await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None);

        Assert.True(sent);
        var message = Assert.Single(sender.Sent);
        Assert.Equal(Email, message.To);

        // Absolute, on the origin the caller passed — a relative link in an email goes nowhere, and this is
        // what the no-op mailer produced. The token is URL-escaped: Identity's tokens routinely contain
        // '+' and '/', which arrive as a space and a path separator if pasted in raw.
        Assert.Contains("https://syntez.flowos.ua/account/reset-password?email=", message.Body);
        Assert.Contains(Uri.EscapeDataString(Token), message.Body);
        Assert.DoesNotContain(Token, message.Body);
    }

    [Fact]
    public async Task Send_TrimsATrailingSlashOnTheOrigin_RatherThanDoublingIt()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua/", CancellationToken.None);

        Assert.Contains("https://syntez.flowos.ua/account/reset-password", Assert.Single(sender.Sent).Body);
    }

    // The case the old mailer got wrong in BOTH directions: it neither sent nor admitted it had not sent.
    [Fact]
    public async Task Send_WithNoSmtpHostConfigured_ReportsFailure_AndDoesNotPretendToSend()
    {
        var sender = new RecordingSender(configured: false);
        var mailer = NewMailer(sender);

        var sent = await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None);

        Assert.False(sent);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task Send_WhenTheTransportReportsATransientFailure_ReportsFailure()
    {
        var sender = new RecordingSender(configured: true) { Result = false };
        var mailer = NewMailer(sender);

        Assert.False(await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None));
    }

    // A permanent refusal (the address is not an address; the server rejected the mailbox) must not escape
    // as an exception: the caller is a form POST whose whole contract is to answer identically either way.
    [Fact]
    public async Task Send_WhenTheTransportRefusesPermanently_ReportsFailure_WithoutThrowing()
    {
        var sender = new RecordingSender(configured: true)
        {
            Throw = new InvalidOperationException("notification.email_address_invalid"),
        };
        var mailer = NewMailer(sender);

        Assert.False(await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None));
    }

    // #4124 — the КЛЮЧ letter travels with this mail now. A REAL composer, not a stub: the wiring is the
    // thing worth testing, and a stub answering null would let every assertion below pass against a mailer
    // that never composes one.
    [Fact]
    public async Task Send_CarriesTheKeyLetterAsTheHtmlAlternative_WithTheLinkAsItsButton()
    {
        var sender = new RecordingSender(configured: true);
        var mailer = NewMailer(sender);

        await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None);

        var message = Assert.Single(sender.Sent);
        Assert.NotNull(message.HtmlBody);

        // КЛЮЧ's eyebrow, and the fill that carries its one action.
        Assert.Contains(">Key<", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("bgcolor=\"#4f6a33\"", message.HtmlBody, StringComparison.Ordinal);

        // The plain-text part is never lost: it is what a text-only client, a screen reader and a spam
        // filter all read, and it still carries the link inline.
        Assert.Contains("https://syntez.flowos.ua/account/reset-password?email=", message.Body, StringComparison.Ordinal);
    }

    // #12621 — the log is read by everyone who can read the logs, so the reset link (which carries the token)
    // must never reach it, and the address reaches it only masked. Covers the no-host line, which once printed
    // the link on purpose, and the transient-failure and permanent-refusal lines.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task Send_NeverWritesTheTokenOrTheWholeAddressToTheLog(bool configured, bool result, bool refuse)
    {
        var sender = new RecordingSender(configured)
        {
            Result = result,
            Throw = refuse ? new InvalidOperationException("mailbox refused") : null,
        };
        var log = new RecordingLogger();
        var mailer = new PasswordResetMailer(sender, new FakeLocalizer(), TestEmailLetterComposer.Create(), log);

        await mailer.SendAsync(Email, Token, "https://syntez.flowos.ua", CancellationToken.None);

        var line = Assert.Single(log.Lines);
        Assert.DoesNotContain(Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(Token), line, StringComparison.Ordinal);
        Assert.DoesNotContain("reset-password", line, StringComparison.Ordinal);
        Assert.DoesNotContain(Email, line, StringComparison.Ordinal);
        Assert.Contains("s•••@example.com", line, StringComparison.Ordinal);
    }

    private static IPasswordResetMailer NewMailer(IEmailSender sender) =>
        new PasswordResetMailer(
            sender, new FakeLocalizer(), TestEmailLetterComposer.Create(),
            NullLogger<PasswordResetMailer>.Instance);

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

    private sealed class RecordingLogger : ILogger<PasswordResetMailer>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    // Echoes the format arguments back into the value, so a body assertion sees the real link rather than
    // a resource key — the point of these tests is what the link IS.
    private sealed class FakeLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, $"{name}|{string.Join(",", arguments)}");
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
