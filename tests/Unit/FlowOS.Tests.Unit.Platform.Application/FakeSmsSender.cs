using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

// A fake, not a mock — per this repo's own rule for a double behind an HTTP-boundary port.
internal sealed class FakeSmsSender : ISmsSender
{
    private readonly List<SmsMessage> _sent = [];

    public bool IsConfigured { get; set; } = true;
    public bool NextSendSucceeds { get; set; } = true;
    public IReadOnlyList<SmsMessage> Sent => _sent;

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        if (NextSendSucceeds)
            _sent.Add(message);

        return Task.FromResult(NextSendSucceeds);
    }
}
