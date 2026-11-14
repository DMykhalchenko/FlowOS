// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// DEC-406 (#10259) — persisted by ORDINAL: append-only, every value numbered in the source.
public enum MeetLinkRequestState
{
    Pending = 0,
    Ready = 1,
    Failed = 2,
}
