// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Вікно чт, 21 грудня вже зайняте» (owner decision 7 Dec, #12320): booking a series is all or none, and the one that cannot be had is named by its date.
// The message is the code, so a caller that only knows codes still shows the generic line; the date is for the one that can say it.
public sealed class HallSeekWindowTakenException : InvalidOperationException
{
    public HallSeekWindowTakenException()
        : base(DomainErrorCodes.HallSeekOffer.WindowTaken)
    {
    }

    public HallSeekWindowTakenException(string message)
        : base(message)
    {
    }

    public HallSeekWindowTakenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public HallSeekWindowTakenException(DateOnly date)
        : base(DomainErrorCodes.HallSeekOffer.WindowTaken)
    {
        Date = date;
    }

    public DateOnly Date { get; }
}
