// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.ClientHttp;

namespace FlowOS.App.PlatformServices;

// A number on a key of the head. A read that failed keeps the last one: the key leads to the list either way, and the list says a failure itself.
internal abstract class ShellCount(IShellIdentity identity)
{
    private int _reads;

    public int Count { get; private set; }

    public event Action? Changed;

    /// <summary>The number, or null when the server gave none.</summary>
    protected abstract Task<int?> AskAsync(Guid actor, CancellationToken cancellationToken);

    public async Task ReadAsync(Guid actor, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        int? count;
        try
        {
            count = await AskAsync(actor, cancellationToken).ConfigureAwait(false);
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
        if (read != _reads || count is not { } known || known == Count)
            return;

        Count = known;
        Changed?.Invoke();
    }

    public void Forget()
    {
        _reads++;
        Count = 0;
        Changed?.Invoke();
    }
}
