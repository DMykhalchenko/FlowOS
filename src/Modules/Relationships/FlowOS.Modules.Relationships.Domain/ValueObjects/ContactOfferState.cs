// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// DEC-422 item 7 (D52-V4): where a person's ONE-TIME offer to show their contact to their teachers stands. null on the profile = never offered. Stored by NAME; append-only, numbers written out.
public enum ContactOfferState
{
    Pending = 0,
    Declined = 1,
    Opened = 2,
}
