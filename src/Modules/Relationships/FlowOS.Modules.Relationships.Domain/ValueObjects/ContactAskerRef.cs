// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public enum ContactAskerKind
{
    Space = 0,
    Teacher = 1,
}

// WHO ASKS (DEC-422): a space or a teacher. A REFERENCE, not an ownership marker — the same shape as FollowedRef (ADR-0016). A Guid and not a TenantId, because ContactRequest is IPlatformOwned (its owner is the person asked)
// and PlatformOwned_Implementations_MustNotCarry_ATenantId forbids a TenantId-typed member on one. The pair «asker, person» is what the 30-day rule counts over, so equality is by both fields.
public readonly record struct ContactAskerRef(ContactAskerKind Kind, Guid Id)
{
    public static ContactAskerRef Space(Guid spaceId) => Of(ContactAskerKind.Space, spaceId);

    public static ContactAskerRef Teacher(Guid teacherId) => Of(ContactAskerKind.Teacher, teacherId);

    private static ContactAskerRef Of(ContactAskerKind kind, Guid id)
    {
        if (id == Guid.Empty)
            throw new InvalidOperationException("relationships.contact_asker_invalid");

        return new ContactAskerRef(kind, id);
    }
}
