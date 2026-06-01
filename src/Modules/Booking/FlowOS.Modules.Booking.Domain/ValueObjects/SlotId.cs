namespace FlowOS.Modules.Booking.Domain.ValueObjects;

public readonly record struct SlotId(Guid Value)
{
    public static SlotId New() => new(Guid.NewGuid());
}
