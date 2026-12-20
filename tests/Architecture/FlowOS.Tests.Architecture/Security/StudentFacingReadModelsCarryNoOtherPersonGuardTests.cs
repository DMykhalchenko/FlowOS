// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// INV-PRIV-003 / DEC-243 item 5 (#7412) — a read model a student or a visitor can reach carries no OTHER person's name, avatar,
/// attendance, favourites or requests, and a number about people is shown without names only from <see cref="AggregateDisclosure.MinimumGroupSize"/> of them.
///
/// The rule lived by spec only. This is a read-contract guard: each student-facing model below is pinned to the EXACT set of its public members, so a new
/// field — of anyone — fails the build until its author has read the invariant and added the member here on purpose. A second, structural rule holds for
/// the demand aggregates: they carry no id of any kind, because an id is what turns a group into a person.
/// </summary>
public sealed class StudentFacingReadModelsCarryNoOtherPersonGuardTests
{
    // The persons these models may name are the TEACHER / owner of the class or profile (a public figure by choice), never a student.
    private static readonly IReadOnlyDictionary<Type, string[]> Allowed = new Dictionary<Type, string[]>
    {
        [typeof(PublicClassSlot)] =
        [
            "Id", "Title", "StartUtc", "EndUtc", "Capacity", "BookedCount", "Status", "PriceKopecks", "InstructorName", "ImageUrl", "Description",
            "InstructorId", "Discipline", "HallName", "HallId", "TeacherAvatarRef", "EventType", "Format", "InstructorNameableInMarkup", "BookingOpenedAtUtc", "Confidential", "TrialOfferKind", "TrialOfferPercent", "SecondDiscipline", // #7669: a fact of the class
        ],
        [typeof(PublicSlotDto)] =
        [
            "SlotId", "TenantId", "Title", "StartUtc", "EndUtc", "Capacity", "InstructorDisplayName", "InstructorActorId", "Discipline", "HallId",
            "PriceKopecks", "OwnerActorId", "EventType", "Format", "BookingOpenedAtUtc", "Confidential",
            "RecurrenceGroupId", // #12147 layer 20: the series id of a class, nothing of another person
            "TrialOfferKind", "TrialOfferPercent", // #12660: the offer the class makes itself, a fact of the class, nothing of a person
        ],
        [typeof(PublicPractitionerProfileDto)] =
        [
            "Id", "ActorId", "DisplayName", "Slug", "Disciplines", "GalleryRefs", "Bio", "SocialLinks", "City", "PracticeSinceYear", "FollowerCount", "Audiences",
            "CoverFocusX", "CoverFocusY", // D52-G1, DEC-424: two numbers 0…1, where the practitioner's own cover is cropped; nothing of another person
        ],
        [typeof(SpaceDemandDto)] = ["SessionRequests", "DisciplineInterest"],
        [typeof(SessionRequestDemandRow)] = ["Day", "Hour", "Format", "People"],
        [typeof(DisciplineInterestRow)] = ["Discipline", "People"],
    };

    private static readonly Type[] DemandAggregates =
        [typeof(SpaceDemandDto), typeof(SessionRequestDemandRow), typeof(DisciplineInterestRow)];

    public static TheoryData<Type> Models()
    {
        var data = new TheoryData<Type>();
        foreach (var type in Allowed.Keys)
            data.Add(type);
        return data;
    }

    public static TheoryData<Type> Aggregates()
    {
        var data = new TheoryData<Type>();
        foreach (var type in DemandAggregates)
            data.Add(type);
        return data;
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void AStudentFacingReadModel_HasExactlyTheMembersItWasReviewedWith(Type model)
    {
        var actual = Members(model).Order(StringComparer.Ordinal).ToArray();
        var expected = Allowed[model].Order(StringComparer.Ordinal).ToArray();

        Assert.True(
            expected.SequenceEqual(actual),
            $"{model.Name} changed its public members (INV-PRIV-003). Added: [{string.Join(", ", actual.Except(expected))}]; removed: [{string.Join(", ", expected.Except(actual))}]. "
                + "A student-facing read model must not carry another student's name, avatar, attendance, favourites or requests — if the new member is none of those, add it to "
                + $"{nameof(Allowed)} in {nameof(StudentFacingReadModelsCarryNoOtherPersonGuardTests)}; if it is, it does not belong on this model.");
    }

    [Theory]
    [MemberData(nameof(Aggregates))]
    public void ADemandAggregate_CarriesNoIdentifierOfAnyKind(Type aggregate)
    {
        foreach (var property in aggregate.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            Assert.False(
                type == typeof(Guid) || type.Name.EndsWith("Id", StringComparison.Ordinal),
                $"{aggregate.Name}.{property.Name} is an identifier — a demand aggregate shows groups, never a person or a request (INV-PRIV-003, DEC-270).");
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void AnAggregateWithoutNames_IsDisclosableFromThree(int people, bool disclosable)
    {
        Assert.Equal(3, AggregateDisclosure.MinimumGroupSize);
        Assert.Equal(disclosable, AggregateDisclosure.IsDisclosable(people));
    }

    private static IEnumerable<string> Members(Type model) => model
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.Name != "EqualityContract")
        .Select(p => p.Name);
}
