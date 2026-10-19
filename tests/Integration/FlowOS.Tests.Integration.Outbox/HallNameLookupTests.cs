// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7311 slice 2b — the names of a SET of halls in one read across tenants, against the real server: halls of two spaces answer together,
/// an id that names no hall is absent. The client's unit suite uses a double of this interface; this runs the actual <c>Contains</c> over the
/// converted struct id.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HallNameLookupTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public HallNameLookupTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task HallsOfTwoSpaces_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var mine = Hall.Create(TenantId.New(), "Світлий зал", 12);
        var theirs = Hall.Create(TenantId.New(), "Малий зал", 6);
        var unknown = Guid.NewGuid();

        await using (var write = Db())
        {
            write.Halls.AddRange(mine, theirs);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var names = await new HallNameLookup(read).GetNamesAsync([mine.Id.Value, theirs.Id.Value, unknown, mine.Id.Value], CancellationToken.None);

        Assert.Equal(2, names.Count);
        Assert.Equal("Світлий зал", names[mine.Id.Value]);
        Assert.Equal("Малий зал", names[theirs.Id.Value]);
        Assert.False(names.ContainsKey(unknown));
    }

    [Fact]
    public async Task NoIds_IsAnEmptyAnswer()
    {
        await using var read = Db();

        Assert.Empty(await new HallNameLookup(read).GetNamesAsync([], CancellationToken.None));
    }
}
