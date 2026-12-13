// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// Where a request stands in «Мої запити» (MySeekRequests, #12147): «Діють» holds Live and Ending, «Завершені» holds SessionAppeared and Faded.
public enum MySeekRequestState
{
    Live,

    // The last MySeekRequestRows.EndingWithin of its 30 days: «закінчується», in rose.
    Ending,

    // «✓ зʼявилось заняття»: the teacher it was addressed to saved a session that answers it.
    SessionAppeared,

    // «згасло»: 30 days passed with no answer, swept or not yet.
    Faded,

    // The space it named does not teach that (D52-X63z, board MySeekRequests).
    DeclinedBySpace,
}
