// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Privacy;

/// <summary>
/// The two dates a privacy request is measured against, and the relationship between them (#4621).
/// </summary>
/// <remarks>
/// <para>One place so the signal and the promise cannot drift apart. Before this, the month lived as a
/// bare <c>OverdueDays = 30</c> on the operator queue and nothing in the product was tied to it: the page
/// coloured a row red on the day the promise was already broken, which is a record of the miss, not a
/// chance to avoid it.</para>
///
/// <para><see cref="Escalation"/> is deliberately shorter than <see cref="FulfilmentPromise"/> by more
/// than a working week. An alert fired at the deadline is an alert raised after it is too late to act on:
/// an export that needs a person to assemble it, or a deletion that needs a decision recorded, cannot be
/// discharged in the hours a same-day warning leaves.</para>
/// </remarks>
public static class PrivacyResponseDeadlines
{
    /// <summary>
    /// GDPR Art. 12(3)'s one month, which the public copy repeats as the promise to the person.
    /// </summary>
    public static readonly TimeSpan FulfilmentPromise = TimeSpan.FromDays(30);

    /// <summary>
    /// When an unfulfilled request is escalated — three weeks, leaving the nine days below.
    /// </summary>
    public static readonly TimeSpan Escalation = TimeSpan.FromDays(21);

    /// <summary>What an escalation buys: the time still left to act when it fires.</summary>
    public static TimeSpan RemainingAtEscalation => FulfilmentPromise - Escalation;
}
