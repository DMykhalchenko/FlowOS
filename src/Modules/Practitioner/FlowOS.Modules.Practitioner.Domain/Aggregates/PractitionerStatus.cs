// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Aggregates;

// Stored by ORDINAL: Suspended = 2 was retired (DEC-139 §5, #12185) and its number stays unused, so Deleted keeps 3.
public enum PractitionerStatus
{
    Draft = 0,
    Active = 1,
    Deleted = 3,
}
