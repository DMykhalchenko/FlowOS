// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Booking;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Tests.Component;

// #12528 layer 9 (D52-J): «Почати» on a published plan, as the real client over the real handlers. The domain decides who may be on a plan; the client
// adds what LearningPaths cannot reach: the studio's CRM client of the person (origin «план») and, for a teacher's plan, the teacher–student edge.
public sealed class PlanStartClientTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();

    private readonly ILearningPathRepository _paths = Substitute.For<ILearningPathRepository>();
    private readonly IEnrollmentRepository _enrollments = Substitute.For<IEnrollmentRepository>();
    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly ILinkedClientCommandLookup _lookup = Substitute.For<ILinkedClientCommandLookup>();

    private PlanStartClient Start()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_paths);
        services.AddSingleton(_enrollments);
        services.AddSingleton(_edges);
        services.AddSingleton(_clients);
        services.AddScoped<EnrolStudentHandler>();
        services.AddScoped<EstablishTeacherEdgeHandler>();
        services.AddScoped<ResolveOrCreateLinkedClientHandler>();
        return new PlanStartClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IPlanSeriesClient>(), Substitute.For<IDisciplineTaxonomyReader>(), _lookup);
    }

    private LearningPath Published(PlanOwner owner)
    {
        var path = LearningPath.Create(owner, "basics", "Vinyasa basics", At);
        path.AddStep("Breath", null, null, true, At);
        path.Publish(At);
        _paths.FindAsync(path.Id, owner, Arg.Any<CancellationToken>()).Returns(path);
        return path;
    }

    [Fact]
    public async Task ATeachersPlan_PutsThePersonOnIt_AndMakesThemTheTeachersStudent()
    {
        var owner = PlanOwner.Practitioner(Teacher);
        var path = Published(owner);

        var id = await Start().StartAsync(owner, path.Id.Value, Student, CancellationToken.None);

        await _enrollments.Received(1).AddAsync(Arg.Is<Enrollment>(e => e.Id.Value == id && e.Subject == EnrollmentSubject.OfActor(Student)), Arg.Any<CancellationToken>());
        await _edges.Received(1).AddTeacherEdgeAsync(Arg.Is<TeacherStudentEdge>(e => e.TeacherId == Teacher && e.StudentId == Student), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStudiosPlan_IsFollowedByTheStudiosClientOfThePerson_ArrivedByAPlan()
    {
        var owner = PlanOwner.Studio(Studio);
        var path = Published(owner);
        var client = FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(Studio, Student, "s@example.com", origin: ClientOrigin.LearningPlan);
        _lookup.ForAsync(Studio, Student, ClientOrigin.LearningPlan, Arg.Any<CancellationToken>())
            .Returns(new ResolveOrCreateLinkedClientCommand(Studio, Student, "s@example.com", null, null, ClientOrigin.LearningPlan));
        _clients.FindByLinkedActorAsync(Studio, Student, Arg.Any<CancellationToken>()).Returns(client);

        await Start().StartAsync(owner, path.Id.Value, Student, CancellationToken.None);

        await _enrollments.Received(1).AddAsync(Arg.Is<Enrollment>(e => e.Subject == EnrollmentSubject.OfClient(client.Id.Value)), Arg.Any<CancellationToken>());
        await _edges.DidNotReceiveWithAnyArgs().AddTeacherEdgeAsync(default!, default);
    }

    // #12553 review: a studio plan unpublished between the sheet and the tap, or a personal one, is refused before the studio's client is resolved —
    // no client «план» is created for a plan the person is not on.
    [Fact]
    public async Task AStudiosPlanThatIsNoLongerPublished_IsRefused_BeforeAnyClientIsMade()
    {
        var owner = PlanOwner.Studio(Studio);
        var path = Published(owner);
        path.Unpublish(At);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start().StartAsync(owner, path.Id.Value, Student, CancellationToken.None));

        Assert.Equal("enrollment.path_not_published", ex.Message);
        await _lookup.DidNotReceiveWithAnyArgs().ForAsync(default, default, default, default);
        await _clients.DidNotReceiveWithAnyArgs().FindByLinkedActorAsync(default, default, default);
    }

    [Fact]
    public async Task PressedTwice_LandsOnTheSameEnrolment()
    {
        var owner = PlanOwner.Practitioner(Teacher);
        var path = Published(owner);
        var existing = Enrollment.Enrol(path, EnrollmentSubject.OfActor(Student), At);
        _enrollments.FindActiveAsync(path.Id, EnrollmentSubject.OfActor(Student), Arg.Any<CancellationToken>()).Returns(existing);

        var id = await Start().StartAsync(owner, path.Id.Value, Student, CancellationToken.None);

        Assert.Equal(existing.Id.Value, id);
        await _enrollments.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task TheTeacher_CannotStartTheirOwnPlan()
    {
        var owner = PlanOwner.Practitioner(Teacher);
        var path = Published(owner);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Start().StartAsync(owner, path.Id.Value, Teacher, CancellationToken.None));

        Assert.Equal("enrollment.cannot_enrol_in_own_plan", ex.Message);
        await _enrollments.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
