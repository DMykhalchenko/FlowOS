// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Shell;

namespace FlowOS.App.PlatformServices;

// Who is signed in, for the avatar of the head and the card it opens (#13842). Read once a person is known and again when they may have changed it on the web.
// A read that failed keeps what was known: the card's keys and its sign-out do not wait for it, and the next opening reads again.
internal sealed class ShellPerson(IPersonFactsReader people, IShellIdentity identity)
{
    private Guid? _actor;
    private int _reads;

    public PersonFacts? Current { get; private set; }

    public event Action? Changed;

    public async Task ReadAsync(Guid actor, CancellationToken cancellationToken)
    {
        if (_actor != actor)
        {
            Forget();
            _actor = actor;
        }

        var read = ++_reads;
        PersonFacts person;
        try
        {
            person = await people.ReadAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false);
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

        // A later read, another person or a sign-out came first.
        if (read != _reads)
            return;

        Current = person;
        Changed?.Invoke();
    }

    public void Forget()
    {
        _reads++;
        _actor = null;
        Current = null;
        Changed?.Invoke();
    }
}
