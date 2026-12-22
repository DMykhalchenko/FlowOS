// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.Auth;

// What the session tells the push registration (net11 3.7, #11872): a person is signed in on this device, or is about to be signed out. Both are best effort — neither may
// fail the sign-in or the sign-out, so an implementation does not throw for a network or a server answer.
public interface IShellPush
{
    Task SignedInAsync(CancellationToken cancellationToken);

    Task SigningOutAsync(CancellationToken cancellationToken);
}
