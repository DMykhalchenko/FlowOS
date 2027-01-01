// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Help;

/// <summary>
/// What the mark key and «Чим допомогти?» show of the person. One per circuit, so the key of the header and the key of a page head read once between them; opening the choice reads again.
/// The app outlives a person, so what was read belongs to the one it was asked for and nobody else sees it.
/// A failed read leaves the calm mark and no actions of the person: help itself stays reachable.
/// </summary>
public sealed class HelpChoiceState(IHelpChoiceClient client, ILogger<HelpChoiceState> logger)
{
    private PlatformActorId? _asked;

    public event Action? Changed;

    public HelpChoice? Current { get; private set; }

    public Task EnsureAsync(PlatformActorId actorId) => _asked == actorId ? Task.CompletedTask : RefreshAsync(actorId);

    public async Task RefreshAsync(PlatformActorId actorId)
    {
        if (_asked != actorId)
        {
            _asked = actorId;
            Current = null;
            Changed?.Invoke();
        }

        HelpChoice? read = null;
        try
        {
            read = await client.GetAsync(actorId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The help choice could not read the classes of the person");
        }

        if (_asked != actorId)
            return;

        Current = read;
        Changed?.Invoke();
    }
}
