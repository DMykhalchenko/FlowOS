// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Student;

/// <summary>The participant's presence on a sealed act: whether the closing form asks it first and, if so, which post-seal path «Так» takes (#3144, #3155).</summary>
public enum ClosingPresence
{
    /// <summary>Already recorded Present (a host roster mark, or an earlier self-attest): the host is the arbiter, so the question is skipped.</summary>
    Settled,

    /// <summary>A TIMEOUT recorded this participant NotFulfilled; «Так» raises their own part to Present. An absence the HOST recorded never classifies here: it is not the participant's to reopen.</summary>
    SelfAttestable,

    /// <summary>A confirmed booking with no part laid; «Так» stands up their Present part.</summary>
    Joinable,

    /// <summary>
    /// A host-marked walk-in whose trust edges are still DORMANT (#3241, #3089: a walk-in's host-mark is the sole source and the beneficiary); «Так» wakes them (#4068).
    /// Routed to Settled it would show an empty trust step and never wake anything.
    /// </summary>
    WalkInCorroborable,
}
