using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerProfileTests
{
    private static readonly PlatformActorId ActorId = PlatformActorId.New();

    [Fact]
    public void Create_WithValidArgs_CreatesProfileInDraftStatus()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        Assert.Equal(PractitionerStatus.Draft, profile.Status);
        Assert.Equal(ActorId, profile.ActorId);
        Assert.Equal("Olena Kovalenko", profile.DisplayName);
    }

    [Fact]
    public void Create_EmitsProfileCreatedEvent()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        var evt = Assert.Single(profile.DomainEvents.OfType<PractitionerProfileCreated>());
        Assert.Equal(ActorId, evt.ActorId);
        Assert.Equal(profile.Id, evt.ProfileId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankDisplayName_Throws(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PractitionerProfile.Create(ActorId, name));

        Assert.Equal("practitioner.display_name_required", ex.Message);
    }

    [Fact]
    public void SetDisplayName_UpdatesTheNameAndEmitsEvent()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        profile.SetDisplayName("Olena Petrenko");

        Assert.Equal("Olena Petrenko", profile.DisplayName);
        var evt = Assert.Single(profile.DomainEvents.OfType<PractitionerDisplayNameSet>());
        Assert.Equal(ActorId, evt.ActorId);
        Assert.Equal("Olena Petrenko", evt.DisplayName);
    }

    [Fact]
    public void SetDisplayName_DoesNotChangeSlug()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");
        var originalSlug = profile.Slug;

        profile.SetDisplayName("Completely Different Name");

        Assert.Equal(originalSlug, profile.Slug);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetDisplayName_WithBlankName_Throws(string name)
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisplayName(name));

        Assert.Equal("practitioner.display_name_required", ex.Message);
    }

    [Fact]
    public void SetDisplayName_OnDeletedProfile_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisplayName("New Name"));

        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }

    [Fact]
    public void Activate_WithDiscipline_TransitionsToActive()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));

        profile.Activate();

        Assert.Equal(PractitionerStatus.Active, profile.Status);
    }

    [Fact]
    public void Activate_WithoutDisciplines_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");

        var ex = Assert.Throws<InvalidOperationException>(profile.Activate);

        Assert.Equal("practitioner.at_least_one_discipline_required", ex.Message);
    }

    [Fact]
    public void Activate_WhenAlreadyActive_Throws()
    {
        var profile = CreateActiveProfile();

        var ex = Assert.Throws<InvalidOperationException>(profile.Activate);

        Assert.Equal("practitioner.profile_not_in_draft", ex.Message);
    }

    [Fact]
    public void Activate_EmitsActivatedEvent()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.Activate();

        Assert.Single(profile.DomainEvents.OfType<PractitionerProfileActivated>());
    }

    [Fact]
    public void Suspend_ActiveProfile_TransitionsToSuspended()
    {
        var profile = CreateActiveProfile();

        profile.Suspend("platform.policy_violation");

        Assert.Equal(PractitionerStatus.Suspended, profile.Status);
    }

    [Fact]
    public void Suspend_CarriesTheOperatorOnTheEvent_DistinctFromThePractitioner()
    {
        var profile = CreateActiveProfile();
        var operatorId = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();

        profile.Suspend("platform.policy_violation", operatorId);

        var suspended = Assert.Single(profile.DomainEvents.OfType<PractitionerProfileSuspended>());
        Assert.Equal(operatorId, suspended.OperatorId);
        Assert.NotEqual(operatorId, suspended.ActorId);
        Assert.Equal(profile.ActorId, suspended.ActorId);
    }

    [Fact]
    public void Suspend_DeletedProfile_Throws()
    {
        var profile = CreateActiveProfile();
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.Suspend("reason"));

        Assert.Equal("practitioner.profile_cannot_be_suspended", ex.Message);
    }

    [Fact]
    public void Delete_ActiveProfile_TransitionsToDeleted()
    {
        var profile = CreateActiveProfile();

        profile.Delete();

        Assert.Equal(PractitionerStatus.Deleted, profile.Status);
    }

    [Fact]
    public void Delete_IsIdempotentOnRepeat_Throws()
    {
        var profile = CreateActiveProfile();
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(profile.Delete);

        Assert.Equal("practitioner.profile_already_deleted", ex.Message);
    }

    // The four avatar tests that stood here are now FlowOSUserTests.SetAvatar_* / ClearAvatar_* (#2681):
    // a face is the person's, not the role's, so the aggregate that guards it is FlowOSUser.

    [Fact]
    public void AddDiscipline_NewDiscipline_AppendsToCollection()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var discipline = new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth);

        profile.AddDiscipline(discipline);

        Assert.Contains(discipline, profile.Disciplines);
    }

    [Fact]
    public void AddDiscipline_Duplicate_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var discipline = new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth);
        profile.AddDiscipline(discipline);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.AddDiscipline(discipline));

        Assert.Equal("practitioner.discipline_already_added", ex.Message);
    }

    [Fact]
    public void RemoveDiscipline_LastDisciplineWhileActive_Throws()
    {
        var profile = CreateActiveProfile();
        var disciplineName = profile.Disciplines.Single().Name;

        var ex = Assert.Throws<InvalidOperationException>(() => profile.RemoveDiscipline(disciplineName));

        Assert.Equal("practitioner.cannot_remove_last_discipline_while_active", ex.Message);
    }

    [Fact]
    public void RemoveDiscipline_OnDeletedProfile_Throws()
    {
        var profile = CreateActiveProfile();
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.RemoveDiscipline("Hatha Yoga"));

        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }

    [Fact]
    public void AddDiscipline_OnDeletedProfile_Throws()
    {
        var profile = CreateActiveProfile();
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Yoga", DisciplineElement.Earth)));

        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }

    [Fact]
    public void RemoveDiscipline_LastDisciplineWhileDraft_Succeeds()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));

        profile.RemoveDiscipline("Hatha Yoga");

        Assert.Empty(profile.Disciplines);
    }

    [Fact]
    public void AddDiscipline_DifferentNames_BothAdded()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var first = new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth);
        var second = new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood);

        profile.AddDiscipline(first);
        profile.AddDiscipline(second);

        Assert.Equal(2, profile.Disciplines.Count);
        Assert.Contains(first, profile.Disciplines);
        Assert.Contains(second, profile.Disciplines);
    }

    [Fact]
    public void AddDiscipline_AtCap_Succeeds()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        for (var i = 0; i < DisciplineSelectionLimit.Max; i++)
            profile.AddDiscipline(new PractitionerDiscipline($"Discipline{i}", "Yoga", DisciplineElement.Earth));

        Assert.Equal(DisciplineSelectionLimit.Max, profile.Disciplines.Count);
    }

    [Fact]
    public void AddDiscipline_ExceedsCap_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        for (var i = 0; i < DisciplineSelectionLimit.Max; i++)
            profile.AddDiscipline(new PractitionerDiscipline($"Discipline{i}", "Yoga", DisciplineElement.Earth));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            profile.AddDiscipline(new PractitionerDiscipline("OneMore", "Yoga", DisciplineElement.Earth)));

        Assert.Equal("practitioner.too_many_disciplines", ex.Message);
    }

    [Fact]
    public void SetDisciplines_AtCap_Succeeds()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max)
            .Select(i => new PractitionerDiscipline($"Discipline{i}", "Yoga", DisciplineElement.Earth))
            .ToList();

        profile.SetDisciplines(disciplines);

        Assert.Equal(DisciplineSelectionLimit.Max, profile.Disciplines.Count);
    }

    [Fact]
    public void SetDisciplines_ExceedsCap_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max + 1)
            .Select(i => new PractitionerDiscipline($"Discipline{i}", "Yoga", DisciplineElement.Earth))
            .ToList();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplines(disciplines));

        Assert.Equal("practitioner.too_many_disciplines", ex.Message);
    }

    [Fact]
    public void AddGalleryItem_AddsItemToGallery()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");

        profile.AddGalleryItem(item);

        Assert.Single(profile.Gallery);
        Assert.Equal(item.Key, profile.Gallery.First().Key);
    }

    [Fact]
    public void AddGalleryItem_DuplicateKey_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(item);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.AddGalleryItem(item));
        Assert.Equal("practitioner.gallery_item_exists", ex.Message);
    }

    [Fact]
    public void AddGalleryItem_ExceedsMaximum_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        for (var i = 0; i < 12; i++)
        {
            var id = Guid.NewGuid().ToString("N");
            profile.AddGalleryItem(MediaRef.From($"p.{id}.{Guid.NewGuid():N}"));
        }

        var ex = Assert.Throws<InvalidOperationException>(() =>
            profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}")));
        Assert.Equal("practitioner.gallery_full", ex.Message);
    }

    [Fact]
    public void ReorderGallery_PutsThePhotosInTheGivenOrder_FirstIsTheCover()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var b = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var c = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(b);
        profile.AddGalleryItem(c);

        profile.ReorderGallery([c, a, b]);

        Assert.Equal([c.Key, a.Key, b.Key], profile.Gallery.Select(g => g.Key));
    }

    [Fact]
    public void ReorderGallery_ADroppedPhoto_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        var b = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(b);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.ReorderGallery([a]));

        Assert.Equal("practitioner.gallery_order_invalid", ex.Message);
        Assert.Equal([a.Key, b.Key], profile.Gallery.Select(g => g.Key));
    }

    [Fact]
    public void ReorderGallery_AForeignPhoto_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));

        var ex = Assert.Throws<InvalidOperationException>(() => profile.ReorderGallery([MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}")]));

        Assert.Equal("practitioner.gallery_order_invalid", ex.Message);
    }

    [Fact]
    public void ReorderGallery_ARepeatedPhoto_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));

        var ex = Assert.Throws<InvalidOperationException>(() => profile.ReorderGallery([a, a]));

        Assert.Equal("practitioner.gallery_order_invalid", ex.Message);
    }

    [Fact]
    public void RemoveGalleryItem_RemovesFromGallery()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(item);

        profile.RemoveGalleryItem(item);

        Assert.Empty(profile.Gallery);
    }

    [Fact]
    public void RemoveGalleryItem_NotFound_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            profile.RemoveGalleryItem(MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh")));
        Assert.Equal("practitioner.gallery_item_not_found", ex.Message);
    }

    [Fact]
    public void SetDefaultGalleryItem_DesignatesTheItem()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(item);

        profile.SetDefaultGalleryItem(item);

        Assert.Equal(item.Key, profile.DefaultGalleryItem?.Key);
    }

    [Fact]
    public void SetDefaultGalleryItem_ItemNotInGallery_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddGalleryItem(MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            profile.SetDefaultGalleryItem(MediaRef.From("p.1111222233334444.5555666677778888")));

        Assert.Equal("practitioner.gallery_item_not_found", ex.Message);
        Assert.Null(profile.DefaultGalleryItem);
    }

    [Fact]
    public void SetDefaultGalleryItem_ReplacesThePreviousChoice()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var first = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        var second = MediaRef.From("p.1111222233334444.5555666677778888");
        profile.AddGalleryItem(first);
        profile.AddGalleryItem(second);

        profile.SetDefaultGalleryItem(first);
        profile.SetDefaultGalleryItem(second);

        Assert.Equal(second.Key, profile.DefaultGalleryItem?.Key);
    }

    [Fact]
    public void ClearDefaultGalleryItem_RemovesTheDesignation()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(item);
        profile.SetDefaultGalleryItem(item);

        profile.ClearDefaultGalleryItem();

        Assert.Null(profile.DefaultGalleryItem);
    }

    [Fact]
    public void RemoveGalleryItem_RemovingTheDefault_ClearsTheDesignation()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var item = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(item);
        profile.SetDefaultGalleryItem(item);

        profile.RemoveGalleryItem(item);

        Assert.Null(profile.DefaultGalleryItem);
    }

    [Fact]
    public void RemoveGalleryItem_RemovingAnotherPhoto_KeepsTheDefault()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var chosen = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        var other = MediaRef.From("p.1111222233334444.5555666677778888");
        profile.AddGalleryItem(chosen);
        profile.AddGalleryItem(other);
        profile.SetDefaultGalleryItem(chosen);

        profile.RemoveGalleryItem(other);

        Assert.Equal(chosen.Key, profile.DefaultGalleryItem?.Key);
    }

    [Fact]
    public void AddGalleryItem_DoesNotDisturbTheDefault()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var chosen = MediaRef.From("p.aaaabbbbccccdddd.eeeeffffgggghhhh");
        profile.AddGalleryItem(chosen);
        profile.SetDefaultGalleryItem(chosen);

        profile.AddGalleryItem(MediaRef.From("p.1111222233334444.5555666677778888"));

        Assert.Equal(chosen.Key, profile.DefaultGalleryItem?.Key);
    }

    private static PractitionerProfile CreateActiveProfile()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.Activate();
        return profile;
    }

    // #5217 — display_name is character varying(200) and neither aggregate enforced it, so a longer name
    // reached the insert and died as a DbUpdateException (a 500). The bound lives in the aggregate, the
    // one place every Web door passes through.
    [Fact]
    public void Create_NameAtTheColumnBound_IsAccepted()
    {
        var profile = PractitionerProfile.Create(ActorId, new string('a', ProfileDisplayName.MaxLength));

        Assert.Equal(ProfileDisplayName.MaxLength, profile.DisplayName.Length);
    }

    [Fact]
    public void Create_NameOneCharacterOverTheBound_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PractitionerProfile.Create(ActorId, new string('a', ProfileDisplayName.MaxLength + 1)));

        Assert.Equal("practitioner.display_name_too_long", ex.Message);
    }

    // The bound is checked on the value that gets STORED, not on the input: padding is not length.
    [Fact]
    public void Create_NameThatFitsOnlyAfterTrimming_IsAcceptedAndStoredTrimmed()
    {
        var padded = "  " + new string('a', ProfileDisplayName.MaxLength) + "  ";

        var profile = PractitionerProfile.Create(ActorId, padded);

        Assert.Equal(new string('a', ProfileDisplayName.MaxLength), profile.DisplayName);
    }

    [Fact]
    public void SetDisplayName_OneCharacterOverTheBound_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetDisplayName(new string('a', ProfileDisplayName.MaxLength + 1)));

        Assert.Equal("practitioner.display_name_too_long", ex.Message);
    }

    [Fact]
    public void SetDisplayName_AtTheBound_IsAccepted()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        profile.SetDisplayName(new string('a', ProfileDisplayName.MaxLength));

        Assert.Equal(ProfileDisplayName.MaxLength, profile.DisplayName.Length);
    }

    // #5737 — DisplayName is PUBLIC (the /practitioners directory row, the /p/{slug} hero), so a value
    // shaped like an email address must never reach it, whichever door it arrives through: a fabricated
    // fallback to the account's own address, or a person mistyping it into a "your name" field.
    [Theory]
    [InlineData("stand.student@demo.flowos.ua")]
    [InlineData("olena@example.com")]
    [InlineData("  olena@example.com  ")]
    public void Create_WithEmailShapedDisplayName_Throws(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PractitionerProfile.Create(ActorId, name));

        Assert.Equal("practitioner.display_name_looks_like_email", ex.Message);
    }

    [Fact]
    public void SetDisplayName_WithEmailShapedDisplayName_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena Kovalenko");

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetDisplayName("olena@example.com"));

        Assert.Equal("practitioner.display_name_looks_like_email", ex.Message);
    }

    // A name that merely CONTAINS an "@" (a handle, a nickname) is not the same shape as an address and
    // must not be caught by the same net — only a full local@domain.tld value is refused.
    [Fact]
    public void Create_WithAtSignButNotEmailShaped_IsAccepted()
    {
        var profile = PractitionerProfile.Create(ActorId, "DJ @Olena");

        Assert.Equal("DJ @Olena", profile.DisplayName);
    }
}
