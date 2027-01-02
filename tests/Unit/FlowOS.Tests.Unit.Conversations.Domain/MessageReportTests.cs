using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// #14135 — what a complaint may be about, and what it remembers.
public sealed class MessageReportTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private Message Support() => Conversation.Start(Student, ConversationParty.Platform, Now).Send(_student, Student, "Complaint", WriteBasis.Support, Now);

    [Fact]
    public void AComplaint_NamesTheOtherSideAndTheMessage_AndWhereItsWordsWent()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var message = conversation.Send(_teacher, Teacher, "Fool", WriteBasis.Platform, Now);
        var support = Support();

        var report = MessageReport.Create(_student, conversation, Student, message, MessageReportReason.Insult, support, Now);

        Assert.Equal((_student, conversation.Id, message.Id, Teacher), (report.ActorId, report.ConversationId, report.MessageId!.Value, report.Reported));
        Assert.Equal((support.ConversationId, support.Id, Now), (report.SupportThreadId, report.SupportMessageId, report.CreatedAt));
    }

    [Fact]
    public void OneDoesNotComplain_AboutOnesOwnMessage_AnotherConversations_OrSupport_AndAStrangerNotAtAll()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var own = conversation.Send(_student, Student, "Mine", WriteBasis.Platform, Now);
        var elsewhere = Conversation.Start(Teacher, ConversationParty.Person(PlatformActorId.New()), Now).Send(_teacher, Teacher, "Hi", WriteBasis.Platform, Now);
        var support = Conversation.Start(Student, ConversationParty.Platform, Now);

        Assert.Equal("conversations.report_invalid", KeyOf(() => MessageReport.ReportedSide(conversation, Student, own)));
        Assert.Equal("conversations.report_invalid", KeyOf(() => MessageReport.ReportedSide(conversation, Student, elsewhere)));
        Assert.Equal("conversations.report_invalid", KeyOf(() => MessageReport.ReportedSide(support, Student, null)));
        Assert.Equal("conversations.not_a_participant", KeyOf(() => MessageReport.ReportedSide(conversation, ConversationParty.Space(TenantId.New()), null)));
        Assert.Equal(Teacher, MessageReport.ReportedSide(conversation, Student, null));
    }

    [Fact]
    public void TheReasonIsOneOfTheList_AndTheDetailsAreTrimmed_OrNone_AndLimited()
    {
        Assert.Equal("conversations.report_reason_required", KeyOf(() => MessageReport.Checked((MessageReportReason)99, null)));
        Assert.Null(MessageReport.Checked(MessageReportReason.Spam, "  "));
        Assert.Equal("every day", MessageReport.Checked(MessageReportReason.Spam, " every day "));
        Assert.Equal(MessageReport.MaxDetailsLength, MessageReport.Checked(MessageReportReason.Spam, new string('a', MessageReport.MaxDetailsLength))!.Length);
        Assert.Equal("conversations.report_details_too_long", KeyOf(() => MessageReport.Checked(MessageReportReason.Spam, new string('a', MessageReport.MaxDetailsLength + 1))));
    }
}
