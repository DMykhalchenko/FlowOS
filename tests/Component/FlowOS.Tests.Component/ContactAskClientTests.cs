// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-422 (#11042) — the Web client is where the right to ask is PROVED, because a ContactRequest is platform-owned and has no tenant filter: an admin of one space must not ask, or read, on behalf of another; a person who is not a
// client of the space is not asked by it; a teacher needs an open edge; and a proof that cannot be read answers «no». Each refusal is checked against the repository, so «refused» means nothing was written or read.
public sealed class ContactAskClientTests
{
    private static readonly PlatformActorId Viewer = PlatformActorId.New();
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly TenantId SpaceA = TenantId.New();
    private static readonly TenantId SpaceB = TenantId.New();

    private readonly IContactRequestRepository _requests = Substitute.For<IContactRequestRepository>();
    private readonly IStudentProfileRepository _profiles = Substitute.For<IStudentProfileRepository>();
    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly ISpaceAuthority _authority = Substitute.For<ISpaceAuthority>();
    private readonly ITenantWriteBasis _basis = Substitute.For<ITenantWriteBasis>();
    private readonly IReleaseFlagGate _flags = Substitute.For<IReleaseFlagGate>();

    public ContactAskClientTests()
    {
        _flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(true);
        _authority.IsOwnerOrAdminAsync(Viewer, SpaceA, Arg.Any<CancellationToken>()).Returns(true);
        _basis.IsLinkedClientAsync(SpaceA, Student, Arg.Any<CancellationToken>()).Returns(true);

        // The person has closed everything: the shape that can be asked.
        var profile = StudentProfile.Provision(Student, "Марія");
        foreach (var channel in new[] { TeacherContactDisclosureKind.Phone, TeacherContactDisclosureKind.Email })
            profile.SetContactShared(channel, shared: false, DateTimeOffset.UnixEpoch, withSpaces: true);
        _profiles.FindByActorAsync(Student, Arg.Any<CancellationToken>()).Returns(profile);
    }

    private IServiceScopeFactory Scopes()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_requests);
        services.AddSingleton(_profiles);
        services.AddSingleton(_edges);
        services.AddSingleton(_authority);
        services.AddSingleton(_basis);
        services.AddScoped<SendContactRequestHandler>();
        services.AddScoped<GetContactAskStateHandler>();
        services.AddScoped<IsOpenTeacherEdgeHandler>();
        services.AddScoped<OpenContactRequestHandler>();
        services.AddScoped<DeclineContactRequestHandler>();
        services.AddScoped<GetContactRequestForStudentHandler>();
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private ContactAskClient Client(ILogger<ContactAskClient>? logger = null) => new(Scopes(), _flags, logger ?? NullLogger<ContactAskClient>.Instance);

    private static string Code(Exception ex) => ex.Message;

    [Fact]
    public async Task ASpaceAdmin_WhoseClientThePersonIs_SendsAsThatSpace_AndTheRequesterIsTheViewer()
    {
        var id = await Client().SendForSpaceAsync(Viewer, SpaceA, Student, "причина", default);

        await _requests.Received(1).AddAsync(
            Arg.Is<ContactRequest>(r => r.Id == id && r.Asker == ContactAskerRef.Space(SpaceA.Value) && r.RequestedBy == Viewer && r.StudentId == Student),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAdminOfAnotherSpace_CannotSendForThisOne_AndNothingIsWritten()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForSpaceAsync(Viewer, SpaceB, Student, null, default));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(ex));
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ANonAdmin_CannotSend()
    {
        _authority.IsOwnerOrAdminAsync(Viewer, SpaceA, Arg.Any<CancellationToken>()).Returns(false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForSpaceAsync(Viewer, SpaceA, Student, null, default));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(ex));
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task APersonWhoIsNotAClientOfTheSpace_IsNotAskedByIt()
    {
        _basis.IsLinkedClientAsync(SpaceA, Student, Arg.Any<CancellationToken>()).Returns(false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForSpaceAsync(Viewer, SpaceA, Student, null, default));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(ex));
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // Fail closed: a proof that cannot be read is «no», for the send and for the state.
    [Fact]
    public async Task AProofThatThrows_AnswersNo_ForTheSendAndForTheState()
    {
        _authority.IsOwnerOrAdminAsync(Viewer, SpaceA, Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new InvalidOperationException("boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForSpaceAsync(Viewer, SpaceA, Student, null, default));
        var state = await Client().GetStateForSpaceAsync(Viewer, SpaceA, Student, default);

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(ex));
        Assert.Equal(ContactAskState.None, state);
        await _requests.DidNotReceiveWithAnyArgs().GetLatestForPairAsync(default, default, default);
    }

    // The proof is read as «no» and the cause must not vanish: one Warning that names the space and the exception, and never a person's id.
    [Fact]
    public async Task AProofThatThrows_IsLogged_WithTheSpaceAndTheCause_AndNeverAPersonsId()
    {
        _authority.IsOwnerOrAdminAsync(Viewer, SpaceA, Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new InvalidOperationException("the database is down"));
        var logger = new ListLogger<ContactAskClient>();

        await Client(logger).GetStateForSpaceAsync(Viewer, SpaceA, Student, default);

        var line = Assert.Single(logger.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(SpaceA.Value.ToString(), line.Message);
        Assert.Contains("the database is down", line.Error);
        Assert.DoesNotContain(Viewer.Value.ToString(), line.Message + line.Error);
        Assert.DoesNotContain(Student.Value.ToString(), line.Message + line.Error);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsSent_AndTheStateReadsNone_WithoutTouchingTheRepository()
    {
        _flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForSpaceAsync(Viewer, SpaceA, Student, null, default));
        var state = await Client().GetStateForSpaceAsync(Viewer, SpaceA, Student, default);

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(ex));
        Assert.Equal(ContactAskState.None, state);
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _requests.DidNotReceiveWithAnyArgs().GetLatestForPairAsync(default, default, default);
    }

    // The state of ANOTHER space's pair is never read through this space's right: the read is made only after the proof, and it is made for the asker the proof named.
    [Fact]
    public async Task TheStateOfAnotherSpacesPair_ReadsNone_AndIsNotQueried()
    {
        var state = await Client().GetStateForSpaceAsync(Viewer, SpaceB, Student, default);

        Assert.Equal(ContactAskState.None, state);
        await _requests.DidNotReceiveWithAnyArgs().GetLatestForPairAsync(default, default, default);
    }

    [Fact]
    public async Task ThePersonAsked_SeesSent_ForTheirOwnAsk_AndTheStateIsReadForTheProvedAsker()
    {
        var ask = ContactRequest.Ask(ContactAskerRef.Space(SpaceA.Value), Viewer, Student, null, DateTimeOffset.UnixEpoch);
        _requests.GetLatestForPairAsync(ContactAskerRef.Space(SpaceA.Value), Student, Arg.Any<CancellationToken>()).Returns(ask);

        Assert.Equal(ContactAskState.Sent, await Client().GetStateForSpaceAsync(Viewer, SpaceA, Student, default));
    }

    [Fact]
    public async Task ATeacherProofThatThrows_IsLoggedToo_AndAnswersNo()
    {
        var teacher = PlatformActorId.New();
        _edges.FindTeacherEdgeAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns<TeacherStudentEdge?>(_ => throw new InvalidOperationException("boom"));
        var logger = new ListLogger<ContactAskClient>();

        Assert.Equal(ContactAskState.None, await Client(logger).GetStateForTeacherAsync(teacher, Student, default));

        Assert.Equal(LogLevel.Warning, Assert.Single(logger.Lines).Level);
    }

    [Fact]
    public async Task ATeacher_NeedsAnOpenEdge_ARevokedOrMissingOneIsRefused()
    {
        var teacher = PlatformActorId.New();

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForTeacherAsync(teacher, Student, null, default));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(missing));

        var edge = TeacherStudentEdge.Open(teacher, Student);
        edge.RevokeChannel();
        _edges.FindTeacherEdgeAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns(edge);
        var revoked = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SendForTeacherAsync(teacher, Student, null, default));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskerInvalid, Code(revoked));
        await _requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        Assert.Equal(ContactAskState.None, await Client().GetStateForTeacherAsync(teacher, Student, default));

        // The positive half in the same test: with an open edge the same call goes through, and the asker is the teacher themself.
        _edges.FindTeacherEdgeAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns(TeacherStudentEdge.Open(teacher, Student));
        await Client().SendForTeacherAsync(teacher, Student, null, default);
        await _requests.Received(1).AddAsync(
            Arg.Is<ContactRequest>(r => r.Asker == ContactAskerRef.Teacher(teacher.Value) && r.RequestedBy == teacher),
            Arg.Any<CancellationToken>());
    }

    // The person's side: a request addressed to someone else answers «not found», the same as a missing one — for the sheet and for both answers — and works with the flag off.
    [Fact]
    public async Task APersonOtherThanTheOneAsked_GetsNotFound_FromTheSheetAndFromBothAnswers_WithTheFlagOff()
    {
        _flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(false);
        var ask = ContactRequest.Ask(ContactAskerRef.Space(SpaceA.Value), Viewer, Student, "причина", DateTimeOffset.UnixEpoch);
        _requests.FindAsync(ask.Id, Arg.Any<CancellationToken>()).Returns(ask);
        var answers = new ContactAskAnswerClient(Scopes());
        var stranger = PlatformActorId.New();

        foreach (var attempt in new Func<Task>[]
                 {
                     () => answers.GetSheetAsync(stranger, ask.Id, default),
                     () => answers.OpenAsync(stranger, ask.Id, true, false, default),
                     () => answers.DeclineAsync(stranger, ask.Id, default),
                     () => answers.DeclineAsync(Student, ContactRequestId.New(), default),
                 })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(attempt);
            Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotFound, Code(ex));
        }

        // The positive half: the person asked reads the sheet, and may answer, whatever the flag says.
        var sheet = await answers.GetSheetAsync(Student, ask.Id, default);
        Assert.Equal("причина", sheet.Reason);
        await answers.DeclineAsync(Student, ask.Id, default);
        Assert.Equal(ContactRequestStatus.Declined, ask.Status);
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message, string Error)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((logLevel, formatter(state, exception), exception?.ToString() ?? string.Empty));
    }
}
