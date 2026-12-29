// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Help;

/// <summary>
/// What the mark key and «Чим допомогти?» show of the person. One per circuit, so the key of the header and the key of a page head read once between them; opening the choice reads again.
/// A failed read leaves the calm mark and no actions of the person: help itself stays reachable.
/// </summary>
public sealed class HelpChoiceState(IHelpChoiceClient client, ILogger<HelpChoiceState> logger)
{
    private bool _asked;

    public event Action? Changed;

    public HelpChoice? Current { get; private set; }

    public Task EnsureAsync(PlatformActorId actorId) => _asked ? Task.CompletedTask : RefreshAsync(actorId);

    public async Task RefreshAsync(PlatformActorId actorId)
    {
        _asked = true;
        try
        {
            Current = await client.GetAsync(actorId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The help choice could not read the classes of the person");
            Current = null;
        }

        Changed?.Invoke();
    }
}
