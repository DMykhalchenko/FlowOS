// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// #13976 — the page-level fake: by default the release flag is off, so no page has the row.
internal sealed class FakeAdsConversionsClient(bool enabled = false, AdsConversionsView? view = null) : IAdsConversionsClient
{
    public AdsConversionsView? View { get; set; } = view ?? AdsConversionsView.NotConnected;
    public string? Refusal { get; set; }
    public List<(AdsConversionsOwner Owner, string? Dataset, string? Token)> Connects { get; } = [];
    public List<AdsConversionsOwner> Disconnects { get; } = [];
    public bool FailsToRead { get; init; }

    /// <summary>Set to hold Meta's answer back until the test gives it.</summary>
    public TaskCompletionSource? Answer { get; init; }

    public bool IsEnabled { get; } = enabled;

    public Task<AdsConversionsView?> GetAsync(AdsConversionsOwner owner, CancellationToken cancellationToken) =>
        FailsToRead ? throw new TimeoutException() : Task.FromResult(View);

    public async Task ConnectAsync(AdsConversionsOwner owner, string? datasetId, string? accessToken, CancellationToken cancellationToken)
    {
        Connects.Add((owner, datasetId, accessToken));
        if (Answer is not null)
            await Answer.Task;
        if (Refusal is not null)
            throw new InvalidOperationException(Refusal);
        View = new AdsConversionsView(true, datasetId, new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
    }

    public Task DisconnectAsync(AdsConversionsOwner owner, CancellationToken cancellationToken)
    {
        Disconnects.Add(owner);
        View = AdsConversionsView.NotConnected;
        return Task.CompletedTask;
    }
}
