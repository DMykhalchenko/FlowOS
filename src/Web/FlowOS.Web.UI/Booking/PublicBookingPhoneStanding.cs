// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>What a typed number already is, asked before the unauthenticated booking form sends a code.</summary>
public enum PublicBookingPhoneStanding
{
    /// <summary>No account holds the number — the visitor registers (or books CRM-only).</summary>
    NoAccount,

    /// <summary>An account is KEYED by the number — verifying the code signs it in.</summary>
    SignIn,

    /// <summary>
    /// A pre-#5135 account holds the number under an email-shaped key. An OTP cannot choose between
    /// accounts (#5403), so the visitor signs in with email instead.
    /// </summary>
    HeldElsewhere,

    /// <summary>
    /// Keyed by one account and CONFIRMED by another (#5520) — a merge only a person can decide.
    /// </summary>
    SplitAcrossAccounts,
}
