// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Notifications;

namespace FlowOS.App.PlatformServices;

// How many events are new, for the bell of the head (#13850). A read that failed keeps the last number: the bell leads to the list either way, and the list says a failure itself.
internal sealed class ShellNewEvents(IMyEventsClient events, IShellIdentity identity)
{
    private int _reads;

    public int Count { get; private set; }

    public event Action? Changed;

    public async Task ReadAsync(Guid actor, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        int count;
        try
        {
            count = await events.CountNewAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false);
        }
        catch (FirstPartySignedOutException)
        {
            if (read == _reads)
                identity.SignOut();
            return;
        }
        catch (Exception e) when (e is HttpRequestException or FirstPartyApiException or OperationCanceledException or System.Text.Json.JsonException)
        {
            return;
        }

        // A later read or a sign-out came first.
        if (read != _reads || count == Count)
            return;

        Count = count;
        Changed?.Invoke();
    }

    public void Forget()
    {
        _reads++;
        Count = 0;
        Changed?.Invoke();
    }
}
