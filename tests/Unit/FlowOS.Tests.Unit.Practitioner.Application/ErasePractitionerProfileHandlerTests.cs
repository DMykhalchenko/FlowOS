// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #12080 (owner, 04.12) — a deleted account's practitioner profile: the photo files go first, then the profile is erased and saved; its old address answers like any address with no profile.
public sealed class ErasePractitionerProfileHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _actor = PlatformActorId.New();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IPractitionerPhotoFiles _files = Substitute.For<IPractitionerPhotoFiles>();
    private readonly MediaRef _photo = MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");
    private readonly PractitionerProfile _profile;

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public ErasePractitionerProfileHandlerTests()
    {
        _profile = PractitionerProfile.Create(_actor, "Олена Коваль");
        _profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        _profile.AddGalleryItem(_photo);
        _profile.Activate();
        _profiles.FindByActorAsync(_actor, Arg.Any<CancellationToken>()).Returns(_profile);
    }

    private Task<bool> Erase() => new ErasePractitionerProfileHandler(_profiles, _files, new Clock()).HandleAsync(new ErasePractitionerProfileCommand(_actor), CancellationToken.None);

    [Fact]
    public async Task ThePhotoFilesGoFirst_ThenTheProfileIsErasedAndSaved()
    {
        Assert.True(await Erase());

        Received.InOrder(() =>
        {
            _files.DeleteAsync(Arg.Is<IReadOnlyCollection<MediaRef>>(p => p.Single() == _photo), Arg.Any<CancellationToken>());
            _profiles.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
        Assert.True(_profile.IsErased);
    }

    [Fact]
    public async Task AFailedFileDeletion_LeavesTheProfileAsItWas_ForTheRedelivery()
    {
        _files.DeleteAsync(Arg.Any<IReadOnlyCollection<MediaRef>>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("store down"));

        await Assert.ThrowsAsync<IOException>(Erase);

        Assert.Equal(PractitionerStatus.Active, _profile.Status);
        Assert.Single(_profile.Gallery);
        await _profiles.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnErasedProfile_AndAnActorWithNone_AreLeftAlone()
    {
        await Erase();
        _files.ClearReceivedCalls();
        _profiles.ClearReceivedCalls();

        Assert.False(await Erase());
        _profiles.FindByActorAsync(_actor, Arg.Any<CancellationToken>()).Returns((PractitionerProfile?)null);
        Assert.False(await Erase());

        await _files.DidNotReceive().DeleteAsync(Arg.Any<IReadOnlyCollection<MediaRef>>(), Arg.Any<CancellationToken>());
        await _profiles.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheErasedProfilesPage_AnswersAsNoProfile()
    {
        var oldSlug = _profile.Slug.Value;
        await Erase();
        _profiles.FindBySlugAsync(_profile.Slug, Arg.Any<CancellationToken>()).Returns(_profile);
        var page = new GetPublicProfileBySlugHandler(_profiles, new AllVisibleHiddenActors());

        Assert.Null(await page.HandleAsync(new GetPublicProfileBySlugQuery(_profile.Slug.Value), CancellationToken.None));
        Assert.Null(await page.HandleAsync(new GetPublicProfileBySlugQuery(oldSlug), CancellationToken.None));
    }
}
