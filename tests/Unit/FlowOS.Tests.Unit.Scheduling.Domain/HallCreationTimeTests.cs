// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7876 — a hall's creation time is set once, is the time its HallCreated fact carries, and no edit moves it.
public sealed class HallCreationTimeTests
{
    [Fact]
    public void Create_StampsTheTimeTheHallCreatedFactCarries()
    {
        var before = DateTimeOffset.UtcNow;
        var hall = Hall.Create(TenantId.New(), "Зал", 10);
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(hall.CreatedAtUtc, before, after);
        Assert.Equal(hall.CreatedAtUtc, hall.DomainEvents.OfType<HallCreated>().Single().OccurredAt);
    }

    [Fact]
    public void Update_NeverMovesTheCreationTime()
    {
        var hall = Hall.Create(TenantId.New(), "Зал", 10);
        var created = hall.CreatedAtUtc;

        hall.Update("Інша назва", 25, "килимки", null);

        Assert.Equal(created, hall.CreatedAtUtc);
    }
}
