// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

public enum TimeChipState
{
    Free,

    // The moment itself is taken: struck through, and not pickable (the domain would refuse a class there, schedule.hall_busy).
    Busy,

    // The moment is free but a class of the chosen length would run into the next stretch: toned, pickable, and said in words.
    Crossing,
}
