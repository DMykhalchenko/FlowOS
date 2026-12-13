// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using ReleaseFlags = FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags;

namespace FlowOS.Tests.Component;

// D52-X10b (#7673, layer 8) — a class of a confidential discipline is stamped confidential where its leader owns the data, only while the release flag is on, and the stamp only ever turns on.
public sealed class ConfidentialClassDefaultsTests
{
    private static readonly DateTimeOffset Start = new(2100, 1, 4, 18, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Hall = TenantId.New();

    private sealed class Taxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element) { element = "Wood"; return true; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
            [new("Art Therapy", "Wood", "Art Therapy", Confidential: true), new("Hatha", "Wood", "Hatha")];
    }

    private static readonly PlatformActorId Leader = PlatformActorId.New();

    private sealed class Profiles(params string[] audiences) : IPractitionerProfileRepository
    {
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            if (audiences.Length == 0)
                return Task.FromResult<PractitionerProfile?>(null);

            var profile = PractitionerProfile.Create(actorId, "Olena");
            profile.SetAudiences(audiences, Start, allowSensitive: true);
            return Task.FromResult<PractitionerProfile?>(profile);
        }

        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken cancellationToken, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static ConfidentialClassDefaults Defaults(bool flagOn, params string[] audiences) =>
        new(new Taxonomy(), flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.SchedulingConfidentialClass) : new OnlyReleaseFlagGate(), new Profiles(audiences));

    private static ScheduleSlot Slot(string discipline, SlotOwner owner) => ScheduleSlot.CreateHistoricalFixture(
        Hall, discipline, new TimeRange(Start, Start.AddHours(1)), 10, discipline, HallId.New(), ownedBy: owner);

    private static Task<bool> For(ConfidentialClassDefaults defaults, string? discipline) => defaults.ForClassAsync(discipline, [], Leader.Value, CancellationToken.None);

    [Fact]
    public async Task ADisciplineThatIsConfidential_IsConfidentialByDefault_OnlyWhileTheFlagIsOn()
    {
        Assert.True(await For(Defaults(flagOn: true), "Art Therapy"));
        Assert.True(await For(Defaults(flagOn: true), "  art therapy "));
        Assert.False(await For(Defaults(flagOn: false), "Art Therapy"));
        Assert.False(await For(Defaults(flagOn: true), "Hatha"));
        Assert.False(await For(Defaults(flagOn: true), null));
    }

    // D52-X10 Q1 — the leader who declares veterans, military families, displaced or pregnant has confidential classes whatever the discipline; «Після поранень» and the neutral ones do not.
    [Theory]
    [InlineData("audience.veterans", true)]
    [InlineData("audience.military-families", true)]
    [InlineData("audience.displaced", true)]
    [InlineData("audience.pregnant", true)]
    [InlineData("audience.post-injury", false)]
    [InlineData("audience.children", false)]
    public async Task ALeadersAudience_MakesTheirClassesConfidentialByDefault_OnlyForTheOnesTheOwnerNamed(string audience, bool expected)
    {
        Assert.Equal(expected, await For(Defaults(flagOn: true, audience), "Hatha"));
        Assert.False(await For(Defaults(flagOn: false, audience), "Hatha"));
    }

    // #7671 (owner, 2026-12-13) — a class marked «Вагітні» is confidential by default, the same rule as for a leader who declares the audience.
    [Theory]
    [InlineData("audience.pregnant", true)]
    [InlineData("audience.children", false)]
    public async Task AClassesOwnAudience_MakesItConfidentialByDefault_ByTheSameList(string audience, bool expected)
    {
        var slot = Slot("Hatha", SlotOwner.Practitioner(Leader));
        slot.SetAudiences([audience]);

        await ConfidentialDefaultStamp.ApplyAsync(slot, Defaults(flagOn: true), CancellationToken.None);

        Assert.Equal(expected, slot.IsConfidential);
    }

    [Fact]
    public async Task TheStamp_IsWrittenWhereTheLeaderOwnsTheData_AndNotOnASpacesOwnClass()
    {
        var leaders = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        var spaces = Slot("Art Therapy", SlotOwner.Studio(Hall));

        await ConfidentialDefaultStamp.ApplyAsync(leaders, Defaults(flagOn: true), CancellationToken.None);
        await ConfidentialDefaultStamp.ApplyAsync(spaces, Defaults(flagOn: true), CancellationToken.None);

        Assert.True(leaders.ConfidentialByDefault);
        Assert.True(leaders.IsConfidential);
        Assert.False(spaces.ConfidentialByDefault);
        Assert.False(spaces.IsConfidential);
    }

    [Fact]
    public async Task WithTheFlagOffOrNoPort_NothingIsStamped()
    {
        var off = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        var noPort = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));

        await ConfidentialDefaultStamp.ApplyAsync(off, Defaults(flagOn: false), CancellationToken.None);
        await ConfidentialDefaultStamp.ApplyAsync(noPort, null, CancellationToken.None);

        Assert.False(off.IsConfidential);
        Assert.False(noPort.IsConfidential);
    }

    [Fact]
    public async Task TheStamp_NeverTurnsOff_WhenTheClassIsLaterOrdinary()
    {
        var slot = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        await ConfidentialDefaultStamp.ApplyAsync(slot, Defaults(flagOn: true), CancellationToken.None);

        await ConfidentialDefaultStamp.ApplyAsync(slot, new Always(false), CancellationToken.None);

        Assert.True(slot.IsConfidential);
    }

    private sealed class Always(bool answer) : IConfidentialClassDefaults
    {
        public Task<bool> ForClassAsync(string? discipline, IReadOnlyList<string> classAudiences, Guid leaderActorId, CancellationToken cancellationToken) => Task.FromResult(answer);
    }
}
