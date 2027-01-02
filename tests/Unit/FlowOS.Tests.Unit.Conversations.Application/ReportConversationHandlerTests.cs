using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// #14135 — a complaint reaches the support desk with the one message it names, and nobody complains for another person or another space.
public sealed class ReportConversationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakePlatformWriteBasis _platform = new() { State = ChannelState.Open };
    private readonly FakeTenantWriteBasis _tenant = new() { Linked = true };
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _adminA = PlatformActorId.New();
    private readonly PlatformActorId _adminB = PlatformActorId.New();
    private readonly TenantId _studioA = TenantId.New();
    private readonly TenantId _studioB = TenantId.New();

    public ReportConversationHandlerTests()
    {
        _authority.Allow(_adminA, _studioA);
        _authority.Allow(_adminB, _studioB);
    }

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);

    private SendMessageHandler Sender() => new(_store, new PartyAccess(_authority), new WriteBasisPolicy(_platform, _tenant), _time);

    private Task<SendMessageResult> SendAsync(PlatformActorId author, ConversationParty from, ConversationParty to, string text) =>
        Sender().HandleAsync(new SendMessageCommand(author, from, to, text), default);

    private Task<ConversationId> ReportAsync(
        PlatformActorId actor, ConversationParty as_, ConversationId conversation, MessageId? message, string? details = null, MessageReportReason reason = MessageReportReason.Threat) =>
        new ReportConversationHandler(_store, new PartyAccess(_authority), Sender(), _time)
            .HandleAsync(new ReportConversationCommand(actor, as_, conversation, message, reason, details, "Complaint · Threats"), default);

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task AComplaint_IsWrittenIntoThePersonsSupportThread_AndTheDeskSeesTheOneMessage()
    {
        await SendAsync(_teacher, Teacher, Student, "Before");
        var threat = await SendAsync(_teacher, Teacher, Student, "You will regret it");

        var thread = await ReportAsync(_student, Student, threat.ConversationId, threat.MessageId, " Not the first time ");

        var row = Assert.Single((await new SupportInboxHandler(_store).HandleAsync(new SupportInboxQuery(SupportInboxFilter.New), default)).Rows);
        Assert.Equal((thread, true, "You will regret it"), (row.Id, row.LastIsReport, row.ReportedText));
        var view = (await new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(thread), default))!;
        Assert.Equal(
            (MessageReportReason.Threat, ConversationPartyKind.Person, _teacher.Value, true, "You will regret it"),
            (view.Report!.Reason, view.Report.ReportedKind, view.Report.ReportedId, view.Report.NamesMessage, view.Report.Text));
        Assert.Equal(["Complaint · Threats\nNot the first time"], view.Messages.Select(m => m.Text));
    }

    [Fact]
    public async Task AComplaintAboutThePerson_NamesNoMessage()
    {
        var first = await SendAsync(_teacher, Teacher, Student, "Hi");

        var thread = await ReportAsync(_student, Student, first.ConversationId, null);

        var report = (await new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(thread), default))!.Report!;
        Assert.Equal((_teacher.Value, false, null), (report.ReportedId, report.NamesMessage, report.Text));
    }

    // Tenant isolation: the administrator of another space, and a person who is not in the conversation, get the same answer as for one that does not exist.
    [Fact]
    public async Task NobodyComplains_ForAnotherSpace_OrAboutAConversationTheyAreNotIn_AndNothingIsStored()
    {
        var studioA = ConversationParty.Space(_studioA);
        var sent = await SendAsync(_student, Student, studioA, "Rude words");

        Assert.Equal("conversations.author_not_authorised_for_space", await KeyOfAsync(() => ReportAsync(_adminB, studioA, sent.ConversationId, sent.MessageId)));
        Assert.Equal("conversations.not_a_participant", await KeyOfAsync(() => ReportAsync(_adminB, ConversationParty.Space(_studioB), sent.ConversationId, sent.MessageId)));
        Assert.Equal("conversations.not_a_participant", await KeyOfAsync(() => ReportAsync(_teacher, Teacher, sent.ConversationId, sent.MessageId)));
        Assert.Empty(_store.StoredReports);
        Assert.Single(_store.StoredMessages);

        await ReportAsync(_adminA, studioA, sent.ConversationId, sent.MessageId);
        Assert.Equal(Student, Assert.Single(_store.StoredReports).Reported);
    }

    [Fact]
    public async Task AMessageOfAnotherConversation_IsRefused_AndNothingIsWrittenToSupport()
    {
        var mine = await SendAsync(_teacher, Teacher, Student, "Hi");
        var foreign = await SendAsync(_teacher, Teacher, ConversationParty.Person(PlatformActorId.New()), "Private");

        Assert.Equal("conversations.report_invalid", await KeyOfAsync(() => ReportAsync(_student, Student, mine.ConversationId, foreign.MessageId)));
        Assert.Equal("conversations.report_details_too_long", await KeyOfAsync(() => ReportAsync(_student, Student, mine.ConversationId, mine.MessageId, new string('a', 1001))));
        Assert.Empty(_store.StoredReports);
        Assert.DoesNotContain(_store.StoredConversations, c => c.IsSupport);
    }

    [Fact]
    public async Task TheDeskStopsShowingTheWords_WhenTheirAuthorIsErased_AndTheComplaintGoes_WhenItsAuthorIs()
    {
        var threat = await SendAsync(_teacher, Teacher, Student, "You will regret it");
        var thread = await ReportAsync(_student, Student, threat.ConversationId, threat.MessageId);
        var export = await new ExportConversationsHandler(_store, new FakeUserMessageTemplateRepository()).HandleAsync(new ExportConversationsQuery(_student), default);
        Assert.Equal(threat.MessageId, Assert.Single(export.Reports!).MessageId);

        await new ErasePersonHandler(_store, new FakeUserMessageTemplateRepository()).HandleAsync(new ErasePersonCommand(_teacher), default);
        var report = (await new SupportThreadHandler(_store).HandleAsync(new SupportThreadQuery(thread), default))!.Report!;
        Assert.Equal((true, null), (report.NamesMessage, report.Text));

        await new ErasePersonHandler(_store, new FakeUserMessageTemplateRepository()).HandleAsync(new ErasePersonCommand(_student), default);
        Assert.Empty(_store.StoredReports);
    }
}
