// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

// #6673 — why a visitor came to the door: to teach, to open a space, or to learn. A UX hint and never an
// authorization: it chooses a new account's FIRST SCREEN and nothing else — no role, no tenant, no skipped gate.
// Both non-default screens are pages whose own POST does the granting (/activate → /account/activate-teacher,
// /onboarding/host → /account/complete-host-onboarding), which is what keeps this type unable to grant.
internal enum RegistrationIntent
{
    Teach,
    Host,
    Learn
}
