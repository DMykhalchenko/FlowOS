// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// Persisted as an ordinal and append-only: what told the teacher a fitting hall exists.
public enum HallSeekNoticeTrigger
{
    // A host in the request's city opened a hall for rent.
    HallOpened = 1,

    // A confirmed rental of a rentable hall was cancelled and the freed window fits the request (a cancelled CLASS is not a match, D52-X63t).
    WindowFreed = 2,
}
