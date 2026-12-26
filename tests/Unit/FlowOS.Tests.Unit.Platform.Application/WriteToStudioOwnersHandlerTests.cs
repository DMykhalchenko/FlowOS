using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7555 layer 8 / #11550 layer 5 (D34-K7, D52-X40, DEC-425) — «Написати власнику»: a reason for EVERY message, the audit entry written BEFORE the message goes
// (an audit that fails fails the write closed), the reason never in the message, and nothing sent for a refusal.
public sealed class WriteToStudioOwnersHandlerTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-11550");
    private static readonly Guid Studio = Guid.NewGuid();
    private const string Reason = "Оплата тарифу не пройшла двічі — нагадати";

    private readonly List<string> _log = [];
    private readonly FakeAudit _audit;
    private readonly IOperatorSupportMessenger _messenger = Substitute.For<IOperatorSupportMessenger>();
    private readonly IPlatformAdminStudioRepository _studios = Substitute.For<IPlatformAdminStudioRepository>();
    private readonly Guid _conversation = Guid.NewGuid();

    public WriteToStudioOwnersHandlerTests()
    {
        _audit = new FakeAudit(_log);
        _studios.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<StudioCore?>(new StudioCore(Studio, "Студія Рух", "rukh", TenantStatus.Active)));
        _messenger.SendToSpaceAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _log.Add("send");
                return Task.FromResult(_conversation);
            });
    }

    private WriteToStudioOwnersHandler Handler() => new(_studios, new OperatorAuditTrail(_audit), _audit, _messenger);

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task AWrite_RecordsTheEntryWithTheReason_BeforeTheMessageGoes_AndReturnsTheConversation()
    {
        var conversation = await Handler().HandleAsync(new WriteToStudioOwnersCommand(Operator, Studio, "  Добрий день!  ", $"  {Reason}  "), default);

        Assert.Equal(_conversation, conversation);
        Assert.Equal(["save", "send"], _log);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(OperatorAuditActions.StudiosWriteToOwner, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Studio, entry.SubjectKind);
        Assert.Equal(Studio, entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        await _messenger.Received(1).SendToSpaceAsync(Operator.Actor, new TenantId(Studio), "  Добрий день!  ", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("коротко")]
    public async Task AWriteWithNoReasonOrATooShortOne_IsRefused_AndRecordsAndSendsNothing(string? reason)
    {
        Assert.Equal("tenant.reason_required", await KeyOfAsync(() => Handler().HandleAsync(new WriteToStudioOwnersCommand(Operator, Studio, "Привіт", reason), default)));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task AWriteWithNoText_IsRefused_AndRecordsAndSendsNothing(string? text)
    {
        Assert.Equal("conversations.message_empty", await KeyOfAsync(() => Handler().HandleAsync(new WriteToStudioOwnersCommand(Operator, Studio, text, Reason), default)));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task AStudioThatDoesNotExist_IsRefused_AndRecordsAndSendsNothing()
    {
        Assert.Equal("tenant.not_found", await KeyOfAsync(() => Handler().HandleAsync(new WriteToStudioOwnersCommand(Operator, Guid.NewGuid(), "Привіт", Reason), default)));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task WhenTheAuditEntryCannotBeWritten_NothingIsSent_TheWriteFailsClosed()
    {
        var failing = new WriteToStudioOwnersHandler(_studios, new OperatorAuditTrail(new FakeAudit(_log) { FailOnSave = true }), new FakeAudit(_log) { FailOnSave = true }, _messenger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.HandleAsync(new WriteToStudioOwnersCommand(Operator, Studio, "Привіт", Reason), default));

        Assert.DoesNotContain("send", _log);
    }

    // #13552 — «Написати викладачу» keeps the same order: the entry first, then the message into the person's thread.
    [Fact]
    public async Task AWriteToATeacher_RecordsTheEntry_ThenSendsToThePerson_AndAShortReasonSendsNothing()
    {
        var teacher = Guid.NewGuid();
        var handler = new WriteToPractitionerHandler(new OperatorAuditTrail(_audit), _audit, _messenger);
        _messenger.SendToPersonAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _log.Add("send");
                return Task.FromResult(_conversation);
            });

        Assert.Equal("tenant.reason_required", await KeyOfAsync(() => handler.HandleAsync(new WriteToPractitionerCommand(Operator, teacher, "Привіт", "коротко"), default)));
        Assert.Empty(_log);

        Assert.Equal(_conversation, await handler.HandleAsync(new WriteToPractitionerCommand(Operator, teacher, "Привіт", Reason), default));
        Assert.Equal(["save", "send"], _log);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal((OperatorAuditActions.PractitionersWrite, OperatorAuditSubjectKind.Practitioner, (Guid?)teacher), (entry.Action, entry.SubjectKind, (Guid?)entry.SubjectId));
        await _messenger.Received(1).SendToPersonAsync(Operator.Actor, PlatformActorId.From(teacher), "Привіт", Arg.Any<CancellationToken>());
    }

    private sealed class FakeAudit(List<string> log) : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];

        public bool FailOnSave { get; init; }

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            log.Add("save");
            return FailOnSave ? throw new InvalidOperationException("audit insert failed") : Task.CompletedTask;
        }

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
