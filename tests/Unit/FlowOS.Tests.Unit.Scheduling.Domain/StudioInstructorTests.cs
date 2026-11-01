using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class StudioInstructorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyDisplayName_ThrowsDisplayNameRequired(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StudioInstructor.Create(TenantId.New(), name));

        Assert.Equal("scheduling.instructor_display_name_required", ex.Message);
    }

    [Fact]
    public void Create_WithDisplayNameTooLong_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StudioInstructor.Create(TenantId.New(), new string('a', 121)));

        Assert.Equal("scheduling.instructor_display_name_too_long", ex.Message);
    }

    [Fact]
    public void Create_WithValidName_EmitsStudioInstructorCreated()
    {
        var tenantId = TenantId.New();

        var instructor = StudioInstructor.Create(tenantId, "  Alice  ");

        Assert.Equal("Alice", instructor.DisplayName);
        var evt = Assert.Single(instructor.DomainEvents.OfType<StudioInstructorCreated>());
        Assert.Equal(tenantId, evt.TenantId);
        Assert.Equal(instructor.Id, evt.InstructorId);
    }

    [Fact]
    public void Create_WithoutAvatarUrl_LeavesItNull()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Erin");

        Assert.Null(instructor.AvatarUrl);
    }

    // #3336 — set-once-at-creation: there is no update command, so this is the only path that can ever
    // set it. AvatarUrl is trimmed the same way DisplayName is (Hall.PhotoUrl's convention).
    [Fact]
    public void Create_WithAvatarUrl_TrimsAndStoresIt()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Frank", "  /media/abc123  ");

        Assert.Equal("/media/abc123", instructor.AvatarUrl);
    }

    [Fact]
    public void LinkActor_WhenNotLinked_SetsLinkedActorIdAndEmitsEvent()
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Bob");
        var actorId = PlatformActorId.New();

        instructor.LinkActor(actorId);

        Assert.Equal(actorId, instructor.LinkedActorId);
        var evt = Assert.Single(instructor.DomainEvents.OfType<InstructorActorLinked>());
        Assert.Equal(actorId, evt.LinkedActorId);
    }

    [Fact]
    public void LinkActor_WhenAlreadyLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Carol");
        instructor.LinkActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            instructor.LinkActor(PlatformActorId.New()));

        Assert.Equal("scheduling.instructor_already_linked", ex.Message);
    }

    [Fact]
    public void LinkActor_WithEmptyGuid_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Dan");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            instructor.LinkActor(new PlatformActorId(Guid.Empty)));

        Assert.Equal("scheduling.instructor_actor_id_invalid", ex.Message);
    }

    [Fact]
    public void Unlink_WhenLinked_ClearsLinkedActorIdAndEmitsEvent()
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Grace");
        var actorId = PlatformActorId.New();
        instructor.LinkActor(actorId);

        instructor.Unlink();

        Assert.Null(instructor.LinkedActorId);
        var evt = Assert.Single(instructor.DomainEvents.OfType<InstructorActorUnlinked>());
        Assert.Equal(tenantId, evt.TenantId);
        Assert.Equal(instructor.Id, evt.InstructorId);
        Assert.Equal(actorId, evt.UnlinkedActorId);
    }

    [Fact]
    public void Unlink_WhenNotLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Heidi");

        var ex = Assert.Throws<InvalidOperationException>(instructor.Unlink);

        Assert.Equal("scheduling.instructor_not_linked", ex.Message);
    }

    [Fact]
    public void Unlink_ThenLinkActor_AllowsRelinkingToADifferentActor()
    {
        // Unlink is not a delete — the roster row survives and can be re-linked, e.g. if the same
        // practitioner is re-invited and accepts again.
        var instructor = StudioInstructor.Create(TenantId.New(), "Ivan");
        instructor.LinkActor(PlatformActorId.New());
        instructor.Unlink();
        var newActorId = PlatformActorId.New();

        instructor.LinkActor(newActorId);

        Assert.Equal(newActorId, instructor.LinkedActorId);
    }

    [Fact]
    public void MarkDeleted_WhenUnlinked_EmitsStudioInstructorDeleted()
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Judy");

        instructor.MarkDeleted();

        var evt = Assert.Single(instructor.DomainEvents.OfType<StudioInstructorDeleted>());
        Assert.Equal(tenantId, evt.TenantId);
        Assert.Equal(instructor.Id, evt.InstructorId);
    }

    [Fact]
    public void MarkDeleted_WhenLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Kevin");
        instructor.LinkActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(instructor.MarkDeleted);

        Assert.Equal("scheduling.instructor_delete_requires_unlinked", ex.Message);
    }

    // DEC-254 D21-N3 — an unlinked instructor is not an organiser (DEC-249) and cannot send a hosting
    // request (DEC-249 D21-K1). The capability is the linked actor; both refusals share this guard.
    [Fact]
    public void CanOrganise_IsFalseWhenUnlinked_TrueAfterLink()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Liam");

        Assert.False(instructor.CanOrganise);

        instructor.LinkActor(PlatformActorId.New());

        Assert.True(instructor.CanOrganise);
    }

    [Fact]
    public void EnsureCanOrganise_WhenUnlinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Mallory");

        var ex = Assert.Throws<InvalidOperationException>(instructor.EnsureCanOrganise);

        Assert.Equal("scheduling.instructor_unlinked_cannot_organise", ex.Message);
    }

    [Fact]
    public void EnsureCanOrganise_WhenLinked_DoesNotThrow()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Niaj");
        instructor.LinkActor(PlatformActorId.New());

        instructor.EnsureCanOrganise();
    }

    [Fact]
    public void UpdateDetails_NormalisesNameAndPhone_AndRaisesUpdated()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.ClearDomainEvents();

        instructor.UpdateDetails("  Дарина  ", "+380 67 123 45 67", Now);

        Assert.Equal("Дарина", instructor.DisplayName);
        Assert.Equal("+380671234567", instructor.Phone);
        Assert.IsType<StudioInstructorUpdated>(Assert.Single(instructor.DomainEvents));
    }

    [Fact]
    public void UpdateDetails_WithoutPhone_ClearsIt()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.UpdateDetails("Дар'я", "+380671234567", Now);

        instructor.UpdateDetails("Дар'я", null, Now);

        Assert.Null(instructor.Phone);
    }

    [Theory]
    [InlineData("12")]
    [InlineData("not a phone")]
    public void UpdateDetails_WithInvalidPhone_Throws(string phone)
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.UpdateDetails("Дар'я", phone, Now));

        Assert.Equal("scheduling.instructor_phone_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_WhenLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.LinkActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.UpdateDetails("Інше", null, Now));

        Assert.Equal("scheduling.instructor_linked_not_editable", ex.Message);
    }

    [Fact]
    public void UpdateDetails_WhenArchived_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.UpdateDetails("Інше", null, Now));

        Assert.Equal("scheduling.instructor_archived", ex.Message);
    }

    [Fact]
    public void Archive_DeletesThePhone_KeepsTheName_AndRaisesArchived()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.UpdateDetails("Дар'я", "+380671234567", Now);
        instructor.ClearDomainEvents();

        instructor.Archive(Now);

        Assert.True(instructor.IsArchived);
        Assert.Null(instructor.Phone);
        Assert.Equal("Дар'я", instructor.DisplayName);
        Assert.IsType<StudioInstructorArchived>(Assert.Single(instructor.DomainEvents));
    }

    [Fact]
    public void Archive_WhenLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.LinkActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.Archive(Now));

        Assert.Equal("scheduling.instructor_archive_requires_unlinked", ex.Message);
    }

    [Fact]
    public void Archive_Twice_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.Archive(Now));

        Assert.Equal("scheduling.instructor_already_archived", ex.Message);
    }

    [Fact]
    public void Anonymise_ReplacesTheName_AndRaisesAnonymised()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я", "/media/a");
        instructor.Archive(Now);
        instructor.ClearDomainEvents();

        instructor.Anonymise(Now);

        Assert.Equal(StudioInstructor.AnonymisedDisplayName, instructor.DisplayName);
        Assert.Null(instructor.AvatarUrl);
        Assert.True(instructor.IsAnonymised);
        Assert.IsType<StudioInstructorAnonymised>(Assert.Single(instructor.DomainEvents));
    }

    [Fact]
    public void Anonymise_WhenNotArchived_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.Anonymise(Now));

        Assert.Equal("scheduling.instructor_anonymise_requires_archived", ex.Message);
    }

    [Fact]
    public void Anonymise_Twice_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.Archive(Now);
        instructor.Anonymise(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.Anonymise(Now));

        Assert.Equal("scheduling.instructor_already_anonymised", ex.Message);
    }

    [Fact]
    public void SetShowOnPublicPage_IsOffByDefault_AndTogglesWithAnEvent()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        Assert.False(instructor.ShowOnPublicPage);
        instructor.ClearDomainEvents();

        instructor.SetShowOnPublicPage(true, Now);

        Assert.True(instructor.ShowOnPublicPage);
        Assert.IsType<StudioInstructorUpdated>(Assert.Single(instructor.DomainEvents));
    }

    [Fact]
    public void SetShowOnPublicPage_ToTheSameValue_RaisesNothing()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.ClearDomainEvents();

        instructor.SetShowOnPublicPage(false, Now);

        Assert.Empty(instructor.DomainEvents);
    }

    [Fact]
    public void SetShowOnPublicPage_WhenLinked_Throws()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.LinkActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => instructor.SetShowOnPublicPage(true, Now));

        Assert.Equal("scheduling.instructor_linked_not_editable", ex.Message);
    }

    [Fact]
    public void Archive_TurnsTheShowFlagOff()
    {
        var instructor = StudioInstructor.Create(TenantId.New(), "Дар'я");
        instructor.SetShowOnPublicPage(true, Now);

        instructor.Archive(Now);

        Assert.False(instructor.ShowOnPublicPage);
    }
}
