// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

    private static ConfidentialClassDefaults Defaults(bool flagOn) =>
        new(new Taxonomy(), flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.SchedulingConfidentialClass) : new OnlyReleaseFlagGate());

    private static ScheduleSlot Slot(string discipline, SlotOwner owner) => ScheduleSlot.CreateHistoricalFixture(
        Hall, discipline, new TimeRange(Start, Start.AddHours(1)), 10, discipline, HallId.New(), ownedBy: owner);

    [Fact]
    public void ADisciplineThatIsConfidential_IsConfidentialByDefault_OnlyWhileTheFlagIsOn()
    {
        Assert.True(Defaults(flagOn: true).ForDiscipline("Art Therapy"));
        Assert.True(Defaults(flagOn: true).ForDiscipline("  art therapy "));
        Assert.False(Defaults(flagOn: false).ForDiscipline("Art Therapy"));
        Assert.False(Defaults(flagOn: true).ForDiscipline("Hatha"));
        Assert.False(Defaults(flagOn: true).ForDiscipline(null));
    }

    [Fact]
    public void TheStamp_IsWrittenWhereTheLeaderOwnsTheData_AndNotOnASpacesOwnClass()
    {
        var leaders = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        var spaces = Slot("Art Therapy", SlotOwner.Studio(Hall));

        ConfidentialDefaultStamp.Apply(leaders, Defaults(flagOn: true));
        ConfidentialDefaultStamp.Apply(spaces, Defaults(flagOn: true));

        Assert.True(leaders.ConfidentialByDefault);
        Assert.True(leaders.IsConfidential);
        Assert.False(spaces.ConfidentialByDefault);
        Assert.False(spaces.IsConfidential);
    }

    [Fact]
    public void WithTheFlagOffOrNoPort_NothingIsStamped()
    {
        var off = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        var noPort = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));

        ConfidentialDefaultStamp.Apply(off, Defaults(flagOn: false));
        ConfidentialDefaultStamp.Apply(noPort, null);

        Assert.False(off.IsConfidential);
        Assert.False(noPort.IsConfidential);
    }

    [Fact]
    public void TheStamp_NeverTurnsOff_WhenTheDisciplineIsLaterOrdinary()
    {
        var slot = Slot("Art Therapy", SlotOwner.Practitioner(PlatformActorId.New()));
        ConfidentialDefaultStamp.Apply(slot, Defaults(flagOn: true));

        ConfidentialDefaultStamp.Apply(slot, new Always(false));

        Assert.True(slot.IsConfidential);
    }

    private sealed class Always(bool answer) : IConfidentialClassDefaults
    {
        public bool ForDiscipline(string? discipline) => answer;
    }
}
