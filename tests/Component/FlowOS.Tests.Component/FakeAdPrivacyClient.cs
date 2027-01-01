// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// Nobody came by an ad unless a test sets Owner.
internal sealed class FakeAdPrivacyClient : IAdPrivacyClient
{
    public AdPrivacyOwner? Owner { get; set; }
    public Exception? Failure { get; set; }
    public List<AdPage> Asked { get; } = [];
    public List<(string RecipientKey, Guid VisitorKey)> TurnedOff { get; } = [];

    public Task<AdPrivacyOwner?> ArrivedForAsync(CancellationToken cancellationToken) => Task.FromResult(Owner);

    public Task<AdPrivacyOwner?> OwnerOfAsync(AdPage page, CancellationToken cancellationToken)
    {
        Asked.Add(page);
        return Task.FromResult(Owner);
    }

    public Task TurnOffAsync(string recipientKey, Guid visitorKey, CancellationToken cancellationToken)
    {
        if (Failure is not null)
            throw Failure;
        TurnedOff.Add((recipientKey, visitorKey));
        return Task.CompletedTask;
    }
}
