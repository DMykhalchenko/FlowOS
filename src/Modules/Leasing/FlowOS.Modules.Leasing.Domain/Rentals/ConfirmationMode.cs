// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

// Persisted by ORDINAL, so append-only, every value carrying its number (AGENTS.md).
public enum ConfirmationMode
{
    // The host answers every request (the default a studio gets until it chooses otherwise).
    Manual = 0,

    // A request that fits the hall hours and clashes with nothing is confirmed without the host.
    Auto = 1,
}
