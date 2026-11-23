using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #11289 — the outbox payload is the event serialised, a log with no retention that erasing an account never reaches. The name, the declared disciplines and the city of a student stay
// in memory and in the profile row, not in that log. Each case reads the serialised event the way the outbox writes it.
public sealed class StudentProfileEventsPayloadTests
{
    private static StudentProfile MakeProfile() =>
        StudentProfile.Provision(new PlatformActorId(Guid.NewGuid()), "Provisioned Name");

    private static string PayloadOf<TEvent>(StudentProfile profile) =>
        JsonSerializer.Serialize(profile.DomainEvents.OfType<TEvent>().Last());

    [Fact]
    public void TheNameOfTheStudent_IsInTheEventInMemory_ButNotInItsPayload()
    {
        var profile = MakeProfile();

        profile.SetDisplayName("Ірина Мороз");

        Assert.Equal("Ірина Мороз", profile.DomainEvents.OfType<StudentDisplayNameSet>().Last().DisplayName);
        var payload = PayloadOf<StudentDisplayNameSet>(profile);
        Assert.DoesNotContain("Ірина", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("DisplayName", payload, StringComparison.Ordinal);
        Assert.Contains("ProfileId", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDeclaredDisciplines_AreInTheEventInMemory_ButNotInItsPayload()
    {
        var profile = MakeProfile();

        profile.SetDisciplinePreferences(["yoga", "pilates"]);

        Assert.Equal(["yoga", "pilates"], profile.DomainEvents.OfType<StudentDisciplinePreferencesSet>().Last().Disciplines);
        var payload = PayloadOf<StudentDisciplinePreferencesSet>(profile);
        Assert.DoesNotContain("pilates", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("Disciplines", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCity_IsInTheEventInMemory_ButNotInItsPayload()
    {
        var profile = MakeProfile();

        profile.SetLocation(new Location("Kharkiv"));

        Assert.Equal("Kharkiv", profile.DomainEvents.OfType<StudentLocationSet>().Last().City);
        var payload = PayloadOf<StudentLocationSet>(profile);
        Assert.DoesNotContain("Kharkiv", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("City", payload, StringComparison.Ordinal);
    }

    // The control: a payload that is only the ids and the instant is still a payload — the rest of the event survives the round trip as a log row, so the test above does not pass by serialising nothing.
    [Fact]
    public void ThePayloadStillNamesTheStudentAndTheMoment()
    {
        var profile = MakeProfile();

        profile.SetLocation(new Location("Odesa"));

        var payload = PayloadOf<StudentLocationSet>(profile);
        Assert.Contains("ActorId", payload, StringComparison.Ordinal);
        Assert.Contains("OccurredAt", payload, StringComparison.Ordinal);
    }
}
