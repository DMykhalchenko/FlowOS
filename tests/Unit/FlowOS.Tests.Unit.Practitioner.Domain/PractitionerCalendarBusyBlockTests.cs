// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001 (#4432).
public sealed class PractitionerCalendarBusyBlockTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_SetsAllFields()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integrationId = PractitionerIntegrationId.New();
        var start = Now;
        var end = Now.AddHours(1);

        var block = PractitionerCalendarBusyBlock.Create(actorId, integrationId, start, end, Now);

        Assert.Equal(actorId, block.ActorId);
        Assert.Equal(integrationId, block.PractitionerIntegrationId);
        Assert.Equal(start, block.StartUtc);
        Assert.Equal(end, block.EndUtc);
        Assert.Equal(Now, block.DetectedAtUtc);
        Assert.NotEqual(Guid.Empty, block.Id);
    }

    [Fact]
    public void Create_WhenEndIsNotAfterStart_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integrationId = PractitionerIntegrationId.New();

        var ex = Assert.Throws<InvalidOperationException>(
            () => PractitionerCalendarBusyBlock.Create(actorId, integrationId, Now, Now, Now));

        Assert.Equal("practitioner_calendar_busy_block.end_before_start", ex.Message);
    }

    // Pattern B's strict personal-calendar privacy rule (google-calendar-blueprint.md): FlowOS never
    // stores a busy block's title, description, attendees, or location — so there is nothing to leak
    // even by a future bug. Enforced structurally, not just by the constructor's own field list, so a
    // later well-intentioned "just add the title for the UI" change fails a test instead of shipping.
    [Fact]
    public void CarriesNoCalendarContentFields()
    {
        var forbiddenNameFragments = new[] { "title", "description", "attendee", "location", "subject", "summary", "notes" };

        var members = typeof(PractitionerCalendarBusyBlock)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.Name)
            .Concat(typeof(PractitionerCalendarBusyBlock)
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Select(f => f.Name));

        var violations = members
            .Where(name => forbiddenNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(violations.Count == 0,
            "PractitionerCalendarBusyBlock must carry no calendar-content fields (Pattern B privacy rule): "
            + string.Join(", ", violations));
    }
}
