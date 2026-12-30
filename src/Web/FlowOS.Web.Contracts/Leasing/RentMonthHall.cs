// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

// One hall of the month. Name is empty for what stands in no hall of the space: a class under a lease that named none, or a hall that is gone.
// People counts only the closed classes that had at least AggregateDisclosure.MinimumGroupSize people; SmallClasses is how many closed classes had fewer, whose number is never carried here.
public sealed record RentMonthHall(string Name, TimeSpan Rented, long ReceivedKopecks, long DueKopecks, int Classes, int People, int SmallClasses)
{
    public long SumKopecks => ReceivedKopecks + DueKopecks;
}
