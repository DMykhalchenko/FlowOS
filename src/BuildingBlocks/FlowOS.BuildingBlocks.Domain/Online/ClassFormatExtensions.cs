// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Online;

// #7308 / DEC-196 — two questions a class's format answers, so no caller has to enumerate formats. A new format is
// placed by answering them once here, not by revisiting every `== ClassFormat.Online` in the codebase.
public static class ClassFormatExtensions
{
    // The class has a room link: it is gated by Pro, counts toward the owner's weekly online quota (D17-Q1), needs
    // its link at open, and the join flow, the reminders and the iCal/Telegram wording apply to it.
    public static bool HasOnlinePart(this ClassFormat format) => format is ClassFormat.Online or ClassFormat.Hybrid;

    // The class happens in a place: a hall or a typed address, with the hall's seats, availability and location.
    public static bool HasPlace(this ClassFormat format) => format is ClassFormat.InPerson or ClassFormat.Hybrid;
}
