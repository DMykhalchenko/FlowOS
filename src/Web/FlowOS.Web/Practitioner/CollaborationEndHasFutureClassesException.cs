// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Practitioner;

// #7438 / DEC-258 item 5 — ending a collaboration is refused while the teacher still leads classes that have not happened. The message is the
// typed domain code (so it localises like every other refusal); the number rides beside it for «Замінити на N заняттях».
public sealed class CollaborationEndHasFutureClassesException : InvalidOperationException
{
    public CollaborationEndHasFutureClassesException()
        : base(DomainErrorCodes.StudioCollaboration.EndHasFutureClasses)
    {
    }

    public CollaborationEndHasFutureClassesException(string message)
        : base(message)
    {
    }

    public CollaborationEndHasFutureClassesException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CollaborationEndHasFutureClassesException(int futureClasses)
        : base(DomainErrorCodes.StudioCollaboration.EndHasFutureClasses)
    {
        FutureClasses = futureClasses;
    }

    public int FutureClasses { get; }
}
