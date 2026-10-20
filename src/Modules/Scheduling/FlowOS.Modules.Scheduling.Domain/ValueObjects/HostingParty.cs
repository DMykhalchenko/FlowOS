// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// Who cancelled a hosting request while it was still Pending: the teacher who asked, or the studio it was
// addressed to. Persisted as a string (EF HasConversion<string>); order is free.
public enum HostingParty
{
    Teacher,
    Studio,
}
