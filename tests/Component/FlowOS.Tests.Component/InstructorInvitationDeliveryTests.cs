using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7437 / D23-K6 — the SMS leg of an instructor's invitation. The stand without the paid key (staging) is the
// first case: it must answer SmsNotConfigured WITHOUT resolving ISmsSender at all, because the sender is a
// typed HttpClient whose construction can throw on a bad BaseUrl.
public sealed class InstructorInvitationDeliveryTests
{
    private sealed class Availability(bool configured) : ISmsChannelAvailability
    {
        public bool IsConfigured { get; } = configured;
    }

    private sealed class Sender(bool result) : ISmsSender
    {
        public bool IsConfigured => true;
        public List<SmsMessage> Sent { get; } = [];

        public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.FromResult(result);
        }
    }

    private sealed class Localizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(name + " {0} {1}", arguments));
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static InstructorInvitationDelivery Build(bool configured, Sender? sender, out IServiceProvider services)
    {
        var collection = new ServiceCollection();
        if (sender is not null)
            collection.AddSingleton<ISmsSender>(sender);
        services = collection.BuildServiceProvider();
        return new InstructorInvitationDelivery(
            new Availability(configured), services, new Localizer(), NullLogger<InstructorInvitationDelivery>.Instance);
    }

    [Fact]
    public async Task WithoutAnSmsKey_AnswersNotConfigured_AndNeverTouchesTheSender()
    {
        // No ISmsSender registered at all: resolving it would throw, which proves the order.
        var delivery = Build(configured: false, sender: null, out _);

        var outcome = await delivery.SendAsync("+380671234567", "Olena", "https://flowos.test/invite/abc", CancellationToken.None);

        Assert.Equal(InstructorInvitationDeliveryOutcome.SmsNotConfigured, outcome);
    }

    [Fact]
    public async Task WithAnSmsKey_SendsTheLinkToThePhone()
    {
        var sender = new Sender(result: true);
        var delivery = Build(configured: true, sender, out _);

        var outcome = await delivery.SendAsync("+380671234567", "Olena", "https://flowos.test/invite/abc", CancellationToken.None);

        Assert.Equal(InstructorInvitationDeliveryOutcome.Sent, outcome);
        var message = Assert.Single(sender.Sent);
        Assert.Equal("+380671234567", message.To);
        Assert.Contains("https://flowos.test/invite/abc", message.Text);
        Assert.Contains("Olena", message.Text);
    }

    [Fact]
    public async Task WhenTheProviderRefuses_AnswersSendFailed()
    {
        var delivery = Build(configured: true, new Sender(result: false), out _);

        var outcome = await delivery.SendAsync("+380671234567", "Olena", "https://flowos.test/invite/abc", CancellationToken.None);

        Assert.Equal(InstructorInvitationDeliveryOutcome.SendFailed, outcome);
    }

    [Fact]
    public async Task WhenTheSenderCannotBeBuilt_AnswersSendFailedInsteadOfThrowing()
    {
        var delivery = Build(configured: true, sender: null, out _);

        var outcome = await delivery.SendAsync("+380671234567", "Olena", "https://flowos.test/invite/abc", CancellationToken.None);

        Assert.Equal(InstructorInvitationDeliveryOutcome.SendFailed, outcome);
    }
}
