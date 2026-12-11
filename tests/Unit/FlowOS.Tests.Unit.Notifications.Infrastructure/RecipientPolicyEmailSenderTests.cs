// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// #8027 / owner decision 2026-10-18 — a stand writes only to its allowed domains and mailboxes; every other letter is logged WITHOUT its body, settles in
// the sink, and the call reports success so nothing is retried. Off, the policy changes nothing.
public sealed class RecipientPolicyEmailSenderTests
{
    private const string Body = "SECRET-BODY-TEXT that must never reach a log line";

    private static EmailMessage To(string address) => new(address, "Нагадування про заняття", Body);

    private static (RecipientPolicyEmailSender Sender, RecordingSender Inner, RecordingSink Sink, ListLogger<RecipientPolicyEmailSender> Log) Build(
        EmailRecipientPolicyOptions policy)
    {
        var inner = new RecordingSender();
        var sink = new RecordingSink();
        var log = new ListLogger<RecipientPolicyEmailSender>();
        var sender = new RecipientPolicyEmailSender(inner, Options.Create(new EmailOptions { RecipientPolicy = policy }), sink, log);
        return (sender, inner, sink, log);
    }

    private static EmailRecipientPolicyOptions Staging() => new()
    {
        Enabled = true,
        AllowedDomains = ["demo.flowos.ua"],
        AllowedAddressesCsv = "owner@example.org, tester@example.net; qa@example.com\ntwo@example.io",
    };

    [Fact]
    public async Task ALetterOutsideTheListIsNotSent_ItIsLoggedAndSettlesInTheSink_AndTheCallReportsSuccess()
    {
        var (sender, inner, sink, log) = Build(Staging());

        var result = await sender.SendAsync(To("real.person@gmail.com"), CancellationToken.None);

        Assert.True(result);
        Assert.Empty(inner.Sent);
        Assert.Equal("real.person@gmail.com", Assert.Single(sink.Delivered).To);
        // #12621 — the recipient is named masked: enough to recognise, never enough to write to.
        Assert.Contains(log.Lines, l => l.Contains("r•••@gmail.com") && l.Contains("Нагадування про заняття"));
        Assert.DoesNotContain(log.Lines, l => l.Contains("real.person@gmail.com"));
    }

    [Fact]
    public async Task TheLogNeverCarriesTheBodyOfAHeldBackLetter()
    {
        var (sender, _, _, log) = Build(Staging());

        await sender.SendAsync(To("real.person@gmail.com"), CancellationToken.None);

        Assert.DoesNotContain(log.Lines, l => l.Contains("SECRET-BODY-TEXT"));
    }

    [Theory]
    [InlineData("stand.host@demo.flowos.ua")]
    [InlineData("Stand.Host@DEMO.FlowOS.ua")]
    [InlineData("owner@example.org")]
    [InlineData("OWNER@Example.Org")]
    [InlineData("tester@example.net")]
    [InlineData("qa@example.com")]
    [InlineData("two@example.io")]
    public async Task AnAllowedDomainOrMailboxGoesOut_MatchedWithoutRegardToCase_AndNeverTouchesTheSink(string address)
    {
        var (sender, inner, sink, _) = Build(Staging());

        var result = await sender.SendAsync(To(address), CancellationToken.None);

        Assert.True(result);
        Assert.Equal(address, Assert.Single(inner.Sent).To);
        Assert.Empty(sink.Delivered);
    }

    [Theory]
    [InlineData("x@sub.demo.flowos.ua")]
    [InlineData("x@xdemo.flowos.ua")]
    [InlineData("x@demo.flowos.ua.evil.example")]
    [InlineData("demo.flowos.ua@gmail.com")]
    [InlineData("other@example.org")]
    public async Task ASubdomainALookAlikeOrAnotherMailboxOnAnAllowedDomainIsNotAllowed(string address)
    {
        var (sender, inner, sink, _) = Build(Staging());

        await sender.SendAsync(To(address), CancellationToken.None);

        Assert.Empty(inner.Sent);
        Assert.Single(sink.Delivered);
    }

    [Fact]
    public async Task WithThePolicyOff_EveryLetterGoesOutAsBefore()
    {
        var (sender, inner, sink, log) = Build(new EmailRecipientPolicyOptions { Enabled = false });

        var result = await sender.SendAsync(To("real.person@gmail.com"), CancellationToken.None);

        Assert.True(result);
        Assert.Single(inner.Sent);
        Assert.Empty(sink.Delivered);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task TheResultOfTheRealSenderIsPassedOnForAnAllowedLetter_ARetryableFailureStaysRetryable()
    {
        var (sender, inner, _, _) = Build(Staging());
        inner.Result = false;

        Assert.False(await sender.SendAsync(To("stand.host@demo.flowos.ua"), CancellationToken.None));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("stand.host@demo.flowos.ua, real.person@gmail.com")]
    [InlineData("stand.host@demo.flowos.ua;real.person@gmail.com")]
    [InlineData("real.person@gmail.com,stand.host@demo.flowos.ua")]
    [InlineData("\"stand.host@demo.flowos.ua\" <real.person@gmail.com>")]
    public async Task FailClosed_AnythingThatIsNotExactlyOneAllowedAddressIsHeldBack_NeverHandedToTheRealSender(string to)
    {
        var (sender, inner, sink, _) = Build(Staging());

        var result = await sender.SendAsync(To(to), CancellationToken.None);

        Assert.True(result);
        Assert.Empty(inner.Sent);
        Assert.Single(sink.Delivered);
    }

    [Fact]
    public async Task WhatGoesOutIsTheAddressThePolicyVerified_NotTheOriginalString()
    {
        var (sender, inner, _, _) = Build(Staging());

        await sender.SendAsync(To("Stand Host <Stand.Host@DEMO.flowos.ua>"), CancellationToken.None);

        Assert.Equal("Stand.Host@DEMO.flowos.ua", Assert.Single(inner.Sent).To);
    }

    [Fact]
    public async Task TheAllowedAddressesList_NotOnlyTheCsv_LetsAMailboxThrough()
    {
        var (sender, inner, _, _) = Build(new EmailRecipientPolicyOptions { Enabled = true, AllowedAddresses = ["tester@example.net"] });

        await sender.SendAsync(To("Tester@Example.Net"), CancellationToken.None);

        Assert.Single(inner.Sent);
    }

    [Fact]
    public async Task WithThePolicyOnAndNothingAllowed_EverythingIsHeldBack_EvenTheDemoDomain()
    {
        var (sender, inner, sink, _) = Build(new EmailRecipientPolicyOptions { Enabled = true });

        await sender.SendAsync(To("stand.host@demo.flowos.ua"), CancellationToken.None);

        Assert.Empty(inner.Sent);
        Assert.Single(sink.Delivered);
    }

    [Fact]
    public async Task ASinkThatThrows_DoesNotBreakTheCall_TheLetterIsStillNotSentAndNothingIsRetried()
    {
        var inner = new RecordingSender();
        var log = new ListLogger<RecipientPolicyEmailSender>();
        var sender = new RecipientPolicyEmailSender(
            inner, Options.Create(new EmailOptions { RecipientPolicy = Staging() }), new ThrowingSink(), log);

        var result = await sender.SendAsync(To("real.person@gmail.com"), CancellationToken.None);

        Assert.True(result);
        Assert.Empty(inner.Sent);
        Assert.Contains(log.Lines, l => l.Contains("did not take"));
    }

    [Fact]
    public void IsConfiguredIsTheRealSendersAnswer()
    {
        var (sender, inner, _, _) = Build(Staging());
        inner.Configured = false;

        Assert.False(sender.IsConfigured);
    }

    [Fact]
    public async Task TheSmtpSinkNeverThrows_WhenNothingListensAtItsHost_OrWhenNoHostIsConfigured()
    {
        var unreachable = new SmtpEmailSink(
            Options.Create(new EmailOptions { RecipientPolicy = new EmailRecipientPolicyOptions { SinkHost = "127.0.0.1", SinkPort = 1 } }),
            new ListLogger<SmtpEmailSink>());
        var noHost = new SmtpEmailSink(Options.Create(new EmailOptions()), new ListLogger<SmtpEmailSink>());

        await unreachable.DeliverAsync(To("real.person@gmail.com"), CancellationToken.None);
        await noHost.DeliverAsync(To("real.person@gmail.com"), CancellationToken.None);
    }

    private sealed class RecordingSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public bool Result { get; set; } = true;

        public bool Configured { get; set; } = true;

        public bool IsConfigured => Configured;

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.FromResult(Result);
        }
    }

    private sealed class RecordingSink : IEmailSink
    {
        public List<EmailMessage> Delivered { get; } = [];

        public Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Delivered.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingSink : IEmailSink
    {
        public Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken) => throw new InvalidOperationException("the sink is down");
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }
}
