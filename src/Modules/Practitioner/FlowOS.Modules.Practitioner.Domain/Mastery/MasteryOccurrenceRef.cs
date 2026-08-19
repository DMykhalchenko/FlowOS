// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Mastery;

// An opaque reference to the completed occurrence that produced one mastery increment. Deliberately a
// bare Guid and not Attendance's ActOccurrenceId: Practitioner must not reference a sibling module, and
// the ref exists only so a redelivered event cannot be counted twice.
public readonly record struct MasteryOccurrenceRef(Guid Value)
{
    public static MasteryOccurrenceRef From(Guid value)
    {
        if (value == Guid.Empty)
            throw new InvalidOperationException("mastery.occurrence_ref_required");

        return new MasteryOccurrenceRef(value);
    }

    public override string ToString() => Value.ToString();
}
