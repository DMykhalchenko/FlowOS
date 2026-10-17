// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

// Who ended a request: the teacher who asked, or the studio that owns the hall. Persisted by ordinal; append-only.
public enum RentalParty
{
    Requester = 0,
    Landlord = 1,
}
