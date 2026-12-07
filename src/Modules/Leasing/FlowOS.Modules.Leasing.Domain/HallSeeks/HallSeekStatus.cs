// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// Persisted as a STRING (HallSeekRequest mapping), and the partial unique index filters on the literal «Open».
// Fulfilled is appended by the layer that books an offer (layer 4).
public enum HallSeekStatus
{
    Open = 1,
    Withdrawn = 2,
    Expired = 3,
    Booked = 4,
}
