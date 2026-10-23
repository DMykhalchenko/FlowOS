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
//
// #6214 — UnauthenticatedBooking is a third question, not a fourth spelling of PhoneOwnership: the
// unauthenticated booking form (#6211) proves receipt for a VISITOR who may have no FlowOSUser at all
// (an unlinked CRM Client, per #6212/#6213), so there is no account for IAccountPhoneConfirmation to
// flip most of the time. Sharing PhoneOwnership's purpose value would let a code this flow issued
// supersede — or be superseded by — an unrelated sign-in/recovery code for the same number in
// PhoneVerificationCodeRepository.FindLatestAsync, exactly the #5413 hazard this column exists to
// close for every purpose it holds.
public enum PhoneOtpPurpose
{
    PhoneOwnership,
    AccountKeyPhoneChange,
    UnauthenticatedBooking,

    // #6362 — a class's conductor adds a person to it by their phone, and the person says the code aloud. A
    // fourth question: the code is typed on SOMEONE ELSE's device, by someone who is signed in as themselves,
    // and it must never be redeemable by any other door for the same number (nor they by this one).
    ConductorAddsParticipant,

    // #8379/DEC-378 — an account with no password proves it is the holder of the account by a code in SMS to ITS OWN
    // confirmed number before its e-mail changes. The number is the account's, never a typed one, and the code must not be
    // redeemable by the sign-in/recovery doors for that same number (nor they by this one) — the #5413 hazard.
    AccountEmailChange,
}
