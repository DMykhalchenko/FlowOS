// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

public enum TimeEntryProblem
{
    None,
    NotATime,
    OffStep,

    // A time the person typed that falls in a stretch the hall is taken (TimeBusySpan): said under the field with the stretch, never silently refused.
    Busy,
}
