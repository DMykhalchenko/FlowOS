// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

public readonly record struct ClientId(Guid Value)
{
    public static ClientId New() => new(Guid.NewGuid());
}
