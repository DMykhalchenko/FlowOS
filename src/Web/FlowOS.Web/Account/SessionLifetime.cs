// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

// #7267 — how long a signed-in browser stays signed in. Sliding, so an active person is never asked again;
// an abandoned device stops being a key after this long. Owner ruling 2026-10-11: every door, no «remember me»
// control on the sign-in surface (it is one field), and the only answer for a shared device is signing out.
internal static class SessionLifetime
{
    internal static readonly TimeSpan Duration = TimeSpan.FromDays(30);
}
