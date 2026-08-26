// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct PractitionerAvailabilityId(Guid Value)
{
    public static PractitionerAvailabilityId New() => new(Guid.NewGuid());
}
