// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// #5413 — the flow a PhoneVerificationCode was minted for. Persisted as a STRING (see AGENTS.md's
// enum-persistence rule): this column did not exist before, so there is no ordinal history to
// preserve, and a string mapping needs no append-only discipline as new purposes are added.
//
// PhoneOwnership covers every door that asks "does this phone belong to whoever is submitting the
// code" — sign-in/registration, forgot-password-phone, and OAuth complete-phone-signup all route
// through VerifyPhoneVerificationCodeCommand/IAccountPhoneConfirmation and answer that same question,
// so they deliberately share one purpose rather than three. AccountKeyPhoneChange is a materially
// different question — an authenticated, password-verified account proving receipt at a NEW number
// that may already belong to someone else — which is exactly why #5413 was reachable by a stranger's
// ordinary sign-in/recovery traffic rather than only by the same person's own retry.
public enum PhoneOtpPurpose
{
    PhoneOwnership,
    AccountKeyPhoneChange,
}
