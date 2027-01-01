// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// Nobody is asked unless a test sets Ask.
internal sealed class FakeAdConsentClient : IAdConsentClient
{
    public AdConsentAsk? Ask { get; set; }
    public List<AdPage> Asked { get; } = [];
    public List<(AdPage Page, Guid VisitorKey, string ClickId, string? UserAgent)> Allowed { get; } = [];

    public Task<AdConsentAsk?> AskForAsync(AdPage page, CancellationToken cancellationToken)
    {
        Asked.Add(page);
        return Task.FromResult(Ask);
    }

    public Task AllowAsync(AdPage page, Guid visitorKey, string clickId, string? userAgent, CancellationToken cancellationToken)
    {
        Allowed.Add((page, visitorKey, clickId, userAgent));
        return Task.CompletedTask;
    }

    public List<(AdPage Page, Guid VisitorKey)> Refused { get; } = [];

    public Task RefuseAsync(AdPage page, Guid visitorKey, CancellationToken cancellationToken)
    {
        Refused.Add((page, visitorKey));
        return Task.CompletedTask;
    }
}
