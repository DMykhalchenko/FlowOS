using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class PersonOccurrenceRelationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private static PersonOccurrenceRelation Row() =>
        PersonOccurrenceRelation.Begin(new PlatformActorId(Guid.NewGuid()), ScheduleSlotId.New(), OccurrenceRelationFlags.Booked, Now.AddDays(1), Now);

    [Fact]
    public void Add_JoinsTheFlag_AndRemoveLeavesTheRestOfThem()
    {
        var row = Row();

        row.Add(OccurrenceRelationFlags.Leads, Now.AddDays(1), Now);
        row.Remove(OccurrenceRelationFlags.Booked, Now);

        Assert.Equal(OccurrenceRelationFlags.Leads, row.Flags);
        Assert.False(row.IsEmpty);
    }

    [Fact]
    public void Remove_OfTheLastFlag_LeavesTheRowEmpty()
    {
        var row = Row();

        row.Remove(OccurrenceRelationFlags.Booked, Now);

        Assert.True(row.IsEmpty);
    }

    [Theory]
    [InlineData(OccurrenceRelationFlags.None)]
    [InlineData(OccurrenceRelationFlags.Leads | OccurrenceRelationFlags.Booked)]
    public void AFlagArgument_MustBeExactlyOneRelation(OccurrenceRelationFlags flag)
    {
        var row = Row();

        Assert.Equal("scheduling.occurrence_relation_single_flag_required", Assert.Throws<InvalidOperationException>(() => row.Add(flag, Now, Now)).Message);
        Assert.Equal("scheduling.occurrence_relation_single_flag_required", Assert.Throws<InvalidOperationException>(() => row.Remove(flag, Now)).Message);
        Assert.Equal("scheduling.occurrence_relation_single_flag_required",
            Assert.Throws<InvalidOperationException>(() => PersonOccurrenceRelation.Begin(row.ActorId, row.SlotId, flag, Now, Now)).Message);
    }

    [Fact]
    public void TheNumbersOfThePersistedFlagsAreFixed()
    {
        Assert.Equal([0, 1, 2, 4], Enum.GetValues<OccurrenceRelationFlags>().Select(f => (int)f).Order());
        Assert.Equal(1, (int)OccurrenceRelationFlags.Leads);
        Assert.Equal(2, (int)OccurrenceRelationFlags.Booked);
        Assert.Equal(4, (int)OccurrenceRelationFlags.Waitlisted);
    }

    [Fact]
    public void TheRowCarriesNoTenant()
    {
        Assert.DoesNotContain(typeof(PersonOccurrenceRelation).GetProperties(), p => p.PropertyType.Name == "TenantId" || p.Name.Contains("Tenant"));
    }
}
