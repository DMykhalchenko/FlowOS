using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Component;

// #3635 — who teaches, on the public class row. The projections carried nothing about the instructor, so
// «Хатха · Марія Савченко» in the mockup could not be served and both public surfaces showed a class with
// no teacher — the field a returning client actually chooses by.
//
// Asserted on the MAPPING rather than through rendered markup, because that is where the two failure modes
// live: a slot with no instructor, and a slot whose roster entry is gone. Both must produce null so the row
// shows nothing; a public page inventing a name is worse than a page missing one.
public sealed class PublicClassInstructorTests
{
    private static readonly Guid Yana = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Removed = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly IReadOnlyDictionary<Guid, string> Roster =
        new Dictionary<Guid, string> { [Yana] = "Яна Юрчишина" };

    [Fact]
    public void A_slot_taught_by_someone_on_the_roster_is_named()
    {
        var name = GetAvailableSlotsHandler.InstructorName(new StudioInstructorId(Yana), Roster);

        Assert.Equal("Яна Юрчишина", name);
    }

    // The control for the test above. Without it, "the row shows no teacher" would pass equally well if the
    // mapping had stopped naming ANYONE — which is the regression this feature can actually suffer.
    [Fact]
    public void A_slot_with_no_instructor_names_nobody()
    {
        var name = GetAvailableSlotsHandler.InstructorName(null, Roster);

        Assert.Null(name);
    }

    // A studio may delete a roster entry after the class was created. The slot still carries the id, and the
    // lookup must come back empty rather than throw or fall back to the id — a public page never renders a
    // guid at a human.
    [Fact]
    public void A_slot_whose_roster_entry_is_gone_names_nobody()
    {
        var name = GetAvailableSlotsHandler.InstructorName(new StudioInstructorId(Removed), Roster);

        Assert.Null(name);
    }

    // Both public projections must answer the same way — they feed the same two surfaces, and a client who
    // sees a teacher on the studio page and no teacher on the class list would be right to distrust both.
    [Fact]
    public void Both_public_projections_carry_the_field()
    {
        var available = new AvailableSlotDto(
            Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1),
            Capacity: 14, Available: 14, InstructorName: "Яна Юрчишина");

        var calendar = new PublicClassSlot(
            Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1),
            Capacity: 14, BookedCount: 0, Status: PublicClassStatus.Open, PriceKopecks: null,
            InstructorName: "Яна Юрчишина");

        Assert.Equal(available.InstructorName, calendar.InstructorName);
    }

    // The field is OPTIONAL by construction, and that is a contract decision, not an accident: a positional
    // record is public API, and every existing construction site must keep compiling. Pinned so that making
    // it required — which would be the natural "tidy-up" — has to face this test first.
    [Fact]
    public void The_field_is_optional_so_existing_construction_sites_keep_compiling()
    {
        var withoutInstructor = new AvailableSlotDto(
            Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 14, 14);

        Assert.Null(withoutInstructor.InstructorName);
    }
}
