using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// D52-X41 (#11550 layer 4) — the operator answers, closes or links an issue on a support thread: a reason for EVERY one, the audit entry written BEFORE the act (an audit that
// fails fails the act closed), the reason never in the message, and nothing done for a refusal.
public sealed class SupportThreadOperatorHandlersTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-11550-4");
    private static readonly Guid Thread = Guid.NewGuid();
    private const string Reason = "Відповідь на питання простору про додавання учасника";

    private readonly List<string> _log = [];
    private readonly FakeAudit _audit;
    private readonly IOperatorSupportThreads _threads = Substitute.For<IOperatorSupportThreads>();

    public SupportThreadOperatorHandlersTests()
    {
        _audit = new FakeAudit(_log);
        _threads.ReplyAsync(Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => Log("reply"));
        _threads.CloseAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Log("close"));
        _threads.LinkTaskAsync(Arg.Any<Guid>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(_ => Log("link"));
    }

    private Task Log(string what)
    {
        _log.Add(what);
        return Task.CompletedTask;
    }

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    private ReplyToSupportThreadHandler Reply() => new(new OperatorAuditTrail(_audit), _audit, _threads);

    private OperatorCloseSupportThreadHandler Close() => new(new OperatorAuditTrail(_audit), _audit, _threads);

    private OperatorLinkSupportTaskHandler Link() => new(new OperatorAuditTrail(_audit), _audit, _threads);

    [Fact]
    public async Task AReply_RecordsTheEntryWithTheReason_BeforeTheMessageGoes()
    {
        await Reply().HandleAsync(new ReplyToSupportThreadCommand(Operator, Thread, "Оновлення приходить у четвер", $"  {Reason}  "), default);

        Assert.Equal(["save", "reply"], _log);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(OperatorAuditActions.SupportReply, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.SupportThread, entry.SubjectKind);
        Assert.Equal(Thread, entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        await _threads.Received(1).ReplyAsync(Operator.Actor, Thread, "Оновлення приходить у четвер", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AClose_RecordsTheEntry_BeforeTheThreadIsClosed()
    {
        await Close().HandleAsync(new OperatorCloseSupportThreadCommand(Operator, Thread, Reason), default);

        Assert.Equal(["save", "close"], _log);
        Assert.Equal(OperatorAuditActions.SupportClose, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task ALink_RecordsTheEntry_BeforeTheNumberIsKept_AndNullClearsIt()
    {
        await Link().HandleAsync(new OperatorLinkSupportTaskCommand(Operator, Thread, 11999, Reason), default);
        await Link().HandleAsync(new OperatorLinkSupportTaskCommand(Operator, Thread, null, Reason), default);

        Assert.Equal(["save", "link", "save", "link"], _log);
        Assert.All(_audit.Entries, e => Assert.Equal(OperatorAuditActions.SupportLinkTask, e.Action));
        await _threads.Received(1).LinkTaskAsync(Thread, 11999, Arg.Any<CancellationToken>());
        await _threads.Received(1).LinkTaskAsync(Thread, null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("коротко")]
    public async Task EveryActWithNoReasonOrATooShortOne_IsRefused_AndRecordsAndDoesNothing(string? reason)
    {
        Assert.Equal("tenant.reason_required", await KeyOfAsync(() => Reply().HandleAsync(new ReplyToSupportThreadCommand(Operator, Thread, "Текст", reason), default)));
        Assert.Equal("tenant.reason_required", await KeyOfAsync(() => Close().HandleAsync(new OperatorCloseSupportThreadCommand(Operator, Thread, reason), default)));
        Assert.Equal("tenant.reason_required", await KeyOfAsync(() => Link().HandleAsync(new OperatorLinkSupportTaskCommand(Operator, Thread, 5, reason), default)));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task AReplyWithNoText_IsRefused_AndRecordsAndSendsNothing(string? text)
    {
        Assert.Equal("conversations.message_empty", await KeyOfAsync(() => Reply().HandleAsync(new ReplyToSupportThreadCommand(Operator, Thread, text, Reason), default)));

        Assert.Empty(_audit.Entries);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task AnAuditThatFails_FailsTheActClosed()
    {
        var failing = new FakeAudit(_log) { FailOnSave = true };

        var key = await KeyOfAsync(() => new ReplyToSupportThreadHandler(new OperatorAuditTrail(failing), failing, _threads)
            .HandleAsync(new ReplyToSupportThreadCommand(Operator, Thread, "Текст", Reason), default));

        Assert.Equal("audit insert failed", key);
        Assert.DoesNotContain("reply", _log);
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
