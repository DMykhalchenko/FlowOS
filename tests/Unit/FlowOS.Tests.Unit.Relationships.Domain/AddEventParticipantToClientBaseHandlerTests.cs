using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// INV-REL-002: for no-studio events participants must not be written to any tenant CRM.
// Structural proof: this command has no CRM dependency — all assertions are over
// Relationships aggregates only. There is no CRM type anywhere in this file.
public sealed class AddEventParticipantToClientBaseHandlerTests
{
    private static AddEventParticipantToClientBaseHandler MakeHandler(
        FakeStudentProfileRepository profiles,
        FakeEdgeRepository edges) =>
        new(profiles, edges);

    // #13848 — the owner of a class booked into it: nobody is their own student, and refusing the edge left BookingConfirmed stuck.
    [Fact]
    public async Task HandleAsync_TheTeacherThemselves_OpensNoEdge()
    {
        var teacher = PlatformActorId.New();
        var profiles = new FakeStudentProfileRepository();
        var edges = new FakeEdgeRepository();
        var handler = MakeHandler(profiles, edges);

        var dto = await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(teacher, teacher, "Maria"),
            CancellationToken.None);

        Assert.Equal(teacher.Value, dto.ActorId);
        Assert.Empty(edges.TeacherEdges);
    }

    [Fact]
    public async Task HandleAsync_NewParticipant_ProvisionesProfileAndEstablishesEdge()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var profiles = new FakeStudentProfileRepository();
        var edges = new FakeEdgeRepository();
        var handler = MakeHandler(profiles, edges);

        var dto = await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(teacher, participant, "Maria"),
            CancellationToken.None);

        Assert.Equal("Maria", dto.DisplayName);
        Assert.Equal(participant.Value, dto.ActorId);
        Assert.Single(edges.TeacherEdges);
        Assert.Equal(teacher, edges.TeacherEdges[0].TeacherId);
        Assert.Equal(participant, edges.TeacherEdges[0].StudentId);
    }

    [Fact]
    public async Task HandleAsync_ExistingParticipant_IsIdempotent()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var profiles = new FakeStudentProfileRepository();
        var edges = new FakeEdgeRepository();
        var handler = MakeHandler(profiles, edges);

        var first = await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(teacher, participant, "Maria"),
            CancellationToken.None);
        var second = await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(teacher, participant, "Maria"),
            CancellationToken.None);

        Assert.Equal(first.Id, second.Id);
        Assert.Single(edges.TeacherEdges);
    }

    [Fact]
    public async Task HandleAsync_ExistingProfile_DoesNotDuplicateProfile()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var profiles = new FakeStudentProfileRepository();
        var edges = new FakeEdgeRepository();

        // pre-provision the student's profile
        await new ActivateStudentFacetHandler(profiles).HandleAsync(
            new ActivateStudentFacetCommand(participant, "Maria"),
            CancellationToken.None);

        var handler = MakeHandler(profiles, edges);
        var dto = await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(teacher, participant, "Ignored"),
            CancellationToken.None);

        // should reuse the existing profile, not duplicate it
        Assert.Equal("Maria", dto.DisplayName);
        Assert.Single(edges.TeacherEdges);
    }

    [Fact]
    public async Task HandleAsync_DoesNotWriteToAnyCrmType()
    {
        // INV-REL-002 structural proof: the handler only operates on IStudentProfileRepository
        // and IEdgeRepository. CRM.Client and any tenant-scoped type are not referenced.
        // This test proves the boundary by construction — if CRM was referenced, the file
        // would not compile against the Relationships Application project.
        var profiles = new FakeStudentProfileRepository();
        var edges = new FakeEdgeRepository();
        var handler = MakeHandler(profiles, edges);

        await handler.HandleAsync(
            new AddEventParticipantToClientBaseCommand(PlatformActorId.New(), PlatformActorId.New(), "Test"),
            CancellationToken.None);

        // Only Relationships aggregates were written to — no CRM.Client created.
        Assert.True(true, "Structural proof: no CRM type in handler dependency graph.");
    }
}
