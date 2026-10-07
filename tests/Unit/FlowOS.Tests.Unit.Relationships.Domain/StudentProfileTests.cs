using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;
using System.Linq;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class StudentProfileTests
{
    [Fact]
    public void Provision_CreatesActiveProfile_AndRaisesEvent()
    {
        var actorId = PlatformActorId.New();

        var profile = StudentProfile.Provision(actorId, "Alice");

        Assert.Equal(actorId, profile.ActorId);
        Assert.Equal("Alice", profile.DisplayName);
        Assert.Equal(StudentStatus.Active, profile.Status);
        var evt = Assert.Single(profile.DomainEvents);
        var provisioned = Assert.IsType<StudentProfileProvisioned>(evt);
        Assert.Equal(actorId, provisioned.ActorId);
        Assert.Equal(profile.Id, provisioned.ProfileId);
        Assert.Equal("Alice", provisioned.DisplayName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Provision_EmptyDisplayName_Throws(string displayName)
    {
        Assert.Throws<InvalidOperationException>(
            () => StudentProfile.Provision(PlatformActorId.New(), displayName));
    }

    [Fact]
    public void SetDisplayName_UpdatesTheNameAndEmitsEvent()
    {
        var actorId = PlatformActorId.New();
        var profile = StudentProfile.Provision(actorId, "Alice");

        profile.SetDisplayName("Alicia");

        Assert.Equal("Alicia", profile.DisplayName);
        var evt = Assert.Single(profile.DomainEvents.OfType<StudentDisplayNameSet>());
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal("Alicia", evt.DisplayName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetDisplayName_WithBlankName_Throws(string displayName)
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisplayName(displayName));

        Assert.Equal("student.display_name_required", ex.Message);
    }

    [Fact]
    public void Provision_IsIPlatformOwned_NoTenantId()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Bob");

        Assert.IsAssignableFrom<FlowOS.BuildingBlocks.Domain.Platform.IPlatformOwned>(profile);
        Assert.Equal(typeof(PlatformActorId), profile.ActorId.GetType());
    }

    [Fact]
    public void Suspend_ActiveProfile_SetsSuspended()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Charlie");

        profile.Suspend("platform.violation");

        Assert.Equal(StudentStatus.Suspended, profile.Status);
    }

    [Fact]
    public void Suspend_AlreadySuspended_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Dave");
        profile.Suspend("platform.violation");

        Assert.Throws<InvalidOperationException>(() => profile.Suspend("platform.violation"));
    }

    [Fact]
    public void Reinstate_SuspendedProfile_SetsActive()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Eve");
        profile.Suspend("platform.violation");

        profile.Reinstate();

        Assert.Equal(StudentStatus.Active, profile.Status);
    }

    [Fact]
    public void Reinstate_ActiveProfile_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Frank");

        Assert.Throws<InvalidOperationException>(() => profile.Reinstate());
    }

    [Fact]
    public void Provision_DoesNotExposeDeletedStatus()
    {
        // HF-1 irreversibility: StudentProfile has no Deleted status.
        var statusValues = Enum.GetNames<StudentStatus>();
        Assert.DoesNotContain("Deleted", statusValues);
    }

    [Fact]
    public void SetDisciplinePreferences_ValidDisciplines_Persisted()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Grace");
        var disciplines = new[] { "Hatha Yoga", "Vinyasa" };

        profile.SetDisciplinePreferences(disciplines);

        Assert.Equal(2, profile.DisciplinePreferences.Count);
        Assert.Contains("Hatha Yoga", profile.DisciplinePreferences);
        Assert.Contains("Vinyasa", profile.DisciplinePreferences);
        Assert.False(profile.OnboardingSkipped);
        Assert.True(profile.IsOnboardingComplete);
        var evt = profile.DomainEvents.OfType<StudentDisciplinePreferencesSet>().Single();
        Assert.Equal(profile.Id, evt.ProfileId);
        Assert.Equal(2, evt.Disciplines.Count);
    }

    [Fact]
    public void SetDisciplinePreferences_EmptyList_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Henry");

        Assert.Throws<InvalidOperationException>(() => profile.SetDisciplinePreferences([]));
    }

    [Fact]
    public void SetDisciplinePreferences_AtCap_Succeeds()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Grace");
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max).Select(i => $"Discipline{i}").ToList();

        profile.SetDisciplinePreferences(disciplines);

        Assert.Equal(DisciplineSelectionLimit.Max, profile.DisciplinePreferences.Count);
    }

    [Fact]
    public void SetDisciplinePreferences_ExceedsCap_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Henry");
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max + 1).Select(i => $"Discipline{i}").ToList();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplinePreferences(disciplines));

        Assert.Equal("student.too_many_disciplines", ex.Message);
    }

    [Fact]
    public void Provision_DisciplinePreferencesIsEmpty_OnboardingNotComplete()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Karen");

        Assert.Empty(profile.DisciplinePreferences);
        Assert.False(profile.OnboardingSkipped);
        Assert.False(profile.IsOnboardingComplete);
    }

    // #5217 — display_name is character varying(200) and nothing between the Web doors and that column
    // enforced it, so a longer name reached the insert and died as a DbUpdateException (a 500). The
    // aggregate is the one place every door passes through, so the bound lives here.
    [Fact]
    public void Provision_NameAtTheColumnBound_IsAccepted()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), new string('a', ProfileDisplayName.MaxLength));

        Assert.Equal(ProfileDisplayName.MaxLength, profile.DisplayName.Length);
    }

    [Fact]
    public void Provision_NameOneCharacterOverTheBound_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => StudentProfile.Provision(PlatformActorId.New(), new string('a', ProfileDisplayName.MaxLength + 1)));

        Assert.Equal("student.display_name_too_long", ex.Message);
    }

    // The bound is checked on the value that gets STORED, not on the input: padding is not length.
    [Fact]
    public void Provision_NameThatFitsOnlyAfterTrimming_IsAcceptedAndStoredTrimmed()
    {
        var padded = "  " + new string('a', ProfileDisplayName.MaxLength) + "  ";

        var profile = StudentProfile.Provision(PlatformActorId.New(), padded);

        Assert.Equal(new string('a', ProfileDisplayName.MaxLength), profile.DisplayName);
    }

    [Fact]
    public void Provision_RaisedEventCarriesTheTrimmedName()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "  Alice  ");

        var evt = Assert.Single(profile.DomainEvents.OfType<StudentProfileProvisioned>());
        Assert.Equal("Alice", evt.DisplayName);
    }

    [Fact]
    public void SetDisplayName_OneCharacterOverTheBound_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetDisplayName(new string('a', ProfileDisplayName.MaxLength + 1)));

        Assert.Equal("student.display_name_too_long", ex.Message);
    }

    [Fact]
    public void SetDisplayName_AtTheBound_IsAccepted()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        profile.SetDisplayName(new string('a', ProfileDisplayName.MaxLength));

        Assert.Equal(ProfileDisplayName.MaxLength, profile.DisplayName.Length);
    }

    // #5806 — mirrors PractitionerProfileTests' own coverage of #5737: this DisplayName is read by
    // other actors (a host resolving a booking/reminder recipient's name, #2514), the same exposure
    // that made an email-shaped value a leak of contact data on the practitioner side.
    [Theory]
    [InlineData("stand.student@demo.flowos.ua")]
    [InlineData("olena@example.com")]
    [InlineData("  olena@example.com  ")]
    public void Provision_WithEmailShapedDisplayName_Throws(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StudentProfile.Provision(PlatformActorId.New(), name));

        Assert.Equal("student.display_name_looks_like_email", ex.Message);
    }

    [Fact]
    public void SetDisplayName_WithEmailShapedDisplayName_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetDisplayName("alice@example.com"));

        Assert.Equal("student.display_name_looks_like_email", ex.Message);
    }

    // A name that merely CONTAINS an "@" (a handle, a nickname) is not the same shape as an address and
    // must not be caught by the same net — only a full local@domain.tld value is refused.
    [Fact]
    public void Provision_WithAtSignButNotEmailShaped_IsAccepted()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "DJ @Alice");

        Assert.Equal("DJ @Alice", profile.DisplayName);
    }

    // DEC-153 piece 1 — student consent to disclose a contact to their teachers.
    [Fact]
    public void SetTeacherContactDisclosure_None_IsTheDefault()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        Assert.Equal(TeacherContactDisclosureKind.None, profile.TeacherContactDisclosureKind);
        Assert.Null(profile.DisclosedTeacherPhone);
        Assert.Null(profile.DisclosedTeacherEmail);
    }

    [Fact]
    public void SetTeacherContactDisclosure_Phone_StoresPhoneAndEmitsEvent()
    {
        var actorId = PlatformActorId.New();
        var profile = StudentProfile.Provision(actorId, "Alice");

        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "+380501234567");

        Assert.Equal(TeacherContactDisclosureKind.Phone, profile.TeacherContactDisclosureKind);
        Assert.Equal("+380501234567", profile.DisclosedTeacherPhone!.Value.Value);
        Assert.Null(profile.DisclosedTeacherEmail);
        var evt = profile.DomainEvents.OfType<StudentTeacherContactDisclosureSet>().Single();
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(profile.Id, evt.ProfileId);
        Assert.Equal(TeacherContactDisclosureKind.Phone, evt.Kind);
    }

    [Fact]
    public void SetTeacherContactDisclosure_Email_StoresEmailAndEmitsEvent()
    {
        var actorId = PlatformActorId.New();
        var profile = StudentProfile.Provision(actorId, "Alice");

        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "alice@example.com");

        Assert.Equal(TeacherContactDisclosureKind.Email, profile.TeacherContactDisclosureKind);
        Assert.Equal("alice@example.com", profile.DisclosedTeacherEmail!.Value.Value);
        Assert.Null(profile.DisclosedTeacherPhone);
        var evt = profile.DomainEvents.OfType<StudentTeacherContactDisclosureSet>().Single();
        Assert.Equal(TeacherContactDisclosureKind.Email, evt.Kind);
    }

    // DEC-170 — the two channels are independent.
    [Fact]
    public void SetTeacherContactDisclosure_SecondChannel_KeepsTheFirst_AndKindIsBoth()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "+380501234567");

        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "alice@example.com");

        Assert.Equal(TeacherContactDisclosureKind.Both, profile.TeacherContactDisclosureKind);
        Assert.Equal("alice@example.com", profile.DisclosedTeacherEmail!.Value.Value);
        Assert.Equal("+380501234567", profile.DisclosedTeacherPhone!.Value.Value);
        Assert.Equal(TeacherContactDisclosureKind.Both, profile.DomainEvents.OfType<StudentTeacherContactDisclosureSet>().Last().Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetTeacherContactDisclosure_BlankValue_ClearsOnlyThatChannel(string? blank)
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "+380501234567");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "alice@example.com");

        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, blank);

        Assert.Null(profile.DisclosedTeacherPhone);
        Assert.Equal("alice@example.com", profile.DisclosedTeacherEmail!.Value.Value);
        Assert.Equal(TeacherContactDisclosureKind.Email, profile.TeacherContactDisclosureKind);
    }

    [Fact]
    public void SetTeacherContactDisclosure_RefusedWrite_LeavesTheOtherChannelAndTheStoredValue()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "+380501234567");

        Assert.Throws<InvalidOperationException>(
            () => profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "not-an-email"));

        Assert.Equal("+380501234567", profile.DisclosedTeacherPhone!.Value.Value);
        Assert.Null(profile.DisclosedTeacherEmail);
    }

    [Fact]
    public void SetTeacherContactDisclosure_BothIsAResultNotAnArgument()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Both, "+380501234567"));

        Assert.Equal("student.teacher_contact_kind_invalid", ex.Message);
    }

    [Fact]
    public void SetTeacherContactDisclosure_None_RevokesAndClearsBoth()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "+380501234567");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "alice@example.com");

        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.None, null);

        Assert.Equal(TeacherContactDisclosureKind.None, profile.TeacherContactDisclosureKind);
        Assert.Null(profile.DisclosedTeacherPhone);
        Assert.Null(profile.DisclosedTeacherEmail);
    }

    [Fact]
    public void SetTeacherContactDisclosure_InvalidPhone_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, "not-a-phone"));

        Assert.Equal("student.teacher_contact_phone_invalid", ex.Message);
        // A refused write must not leave the aggregate in a partially-changed state.
        Assert.Equal(TeacherContactDisclosureKind.None, profile.TeacherContactDisclosureKind);
    }

    [Fact]
    public void SetTeacherContactDisclosure_InvalidEmail_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, "not-an-email"));

        Assert.Equal("student.teacher_contact_email_invalid", ex.Message);
        Assert.Equal(TeacherContactDisclosureKind.None, profile.TeacherContactDisclosureKind);
    }

    [Fact]
    public void SetTeacherContactDisclosure_InvalidKind_Throws()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Alice");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetTeacherContactDisclosure((TeacherContactDisclosureKind)99, null));

        Assert.Equal("student.teacher_contact_kind_invalid", ex.Message);
    }
}
