using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7588 (DEC-323): the steps of a lead, the audited contact key, the cities of 90 days.
public class ConversionLeadStepsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 10, 0, 0, TimeSpan.Zero);

    private static async Task<ConversionLead> StoredRequestAsync(FakeConversionLeadRepository repository, string contact = "+380 67 123 45 67", string city = "Ужгород")
    {
        var lead = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Студія «Кора»", contact, city, null, Now);
        await repository.AddAsync(lead, CancellationToken.None);
        return lead;
    }

    [Theory]
    [InlineData(ConversionLeadStep.ScheduleMoved, OperatorAuditActions.ConversionLeadsScheduleMoved)]
    [InlineData(ConversionLeadStep.BookingShown, OperatorAuditActions.ConversionLeadsBookingShown)]
    [InlineData(ConversionLeadStep.SpaceCreated, OperatorAuditActions.ConversionLeadsSpaceCreated)]
    public async Task Advance_WritesOneAuditEntry_PerTheStep(ConversionLeadStep step, string action)
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = await StoredRequestAsync(repository);
        lead.Answer(TestOperator.Context.Actor, Now);
        if (step is ConversionLeadStep.SpaceCreated)
            lead.ShowBooking(TestOperator.Context.Actor, Now);

        await new AdvanceConversionLeadHandler(repository, audit.Trail())
            .HandleAsync(new AdvanceConversionLeadCommand(lead.Id, step, TestOperator.Context, "a reason for the audit"), Now, CancellationToken.None);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(action, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.ConversionLead, entry.SubjectKind);
        Assert.Equal(lead.Id.Value, entry.SubjectId);
    }

    [Fact]
    public async Task Advance_OutOfOrder_WritesNoAuditEntry_AndSavesNothing()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = await StoredRequestAsync(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AdvanceConversionLeadHandler(repository, audit.Trail())
            .HandleAsync(new AdvanceConversionLeadCommand(lead.Id, ConversionLeadStep.SpaceCreated, TestOperator.Context, "a reason for the audit"), Now, CancellationToken.None));

        Assert.Equal("conversion.lead_step_out_of_order", ex.Message);
        Assert.Empty(audit.Entries);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task RevealContact_ReturnsTheContact_AndAuditsWhoLooked()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = await StoredRequestAsync(repository, "@maria_yoga");

        var revealed = await new RevealConversionLeadContactHandler(repository, audit.Trail())
            .HandleAsync(new RevealConversionLeadContactCommand(lead.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(new RevealedLeadContact(LeadContactKind.Telegram, "@maria_yoga"), revealed);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.ConversionLeadsRevealContact, entry.Action);
        Assert.Equal(TestOperator.Context.Actor, entry.ActorId);
        Assert.Equal(lead.Id.Value, entry.SubjectId);
        Assert.Equal(1, repository.SaveCount);
    }

    // DEC-306 (#7560): a contact is never shown without the reason, and a blank one writes nothing.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task RevealContact_WithoutAReason_IsRefused_ShowsNothing_AndAuditsNothing(string? reason)
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = await StoredRequestAsync(repository, "@maria_yoga");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RevealConversionLeadContactHandler(repository, audit.Trail())
            .HandleAsync(new RevealConversionLeadContactCommand(lead.Id, TestOperator.Context, reason!), CancellationToken.None));

        Assert.Equal("platform.audit_reason_required", ex.Message);
        Assert.Empty(audit.Entries);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task RevealContact_OfAClosedLead_RefusesAndAuditsNothing()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = await StoredRequestAsync(repository);
        lead.Dismiss(TestOperator.Context.Actor, Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RevealConversionLeadContactHandler(repository, audit.Trail())
            .HandleAsync(new RevealConversionLeadContactCommand(lead.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("conversion.contact_not_kept", ex.Message);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task TheList_NeverCarriesTheFullContact_OnlyTheMask()
    {
        var repository = new FakeConversionLeadRepository();
        await StoredRequestAsync(repository, "+380 67 123 45 67");

        var items = await new GetConversionLeadsInStatesQueryHandler(repository)
            .HandleAsync(new GetConversionLeadsInStatesQuery([ConversionLeadStatus.Unanswered]), CancellationToken.None);

        var item = Assert.Single(items);
        Assert.Equal("••• 45 67", item.MaskedContact);
        Assert.DoesNotContain("380", item.MaskedContact);
    }

    [Fact]
    public async Task InWork_IsAnsweredAndBookingShownTogether_OldestSubmittedFirst()
    {
        var repository = new FakeConversionLeadRepository();
        var newer = ConversionLead.CaptureRequest(ConversionLeadRole.Teacher, "Йога", "@maria_yoga", "Київ", null, Now.AddDays(1));
        var older = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Зал", "+380 67 111 22 33", "Львів", null, Now);
        var fresh = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Нова", "+380 67 999 88 77", "Одеса", null, Now);
        foreach (var l in new[] { newer, older, fresh })
            await repository.AddAsync(l, CancellationToken.None);
        newer.Answer(TestOperator.Context.Actor, Now.AddDays(2));
        older.Answer(TestOperator.Context.Actor, Now.AddDays(2));
        older.ShowBooking(TestOperator.Context.Actor, Now.AddDays(3));

        var items = await new GetConversionLeadsInStatesQueryHandler(repository).HandleAsync(
            new GetConversionLeadsInStatesQuery([ConversionLeadStatus.Answered, ConversionLeadStatus.BookingShown]), CancellationToken.None);

        Assert.Equal([older.Id.Value, newer.Id.Value], items.Select(i => i.Id));
    }

    [Fact]
    public async Task Cities_CountEveryApplicationOfTheLast90Days_MostFirst_AndSkipOlderOnes()
    {
        var repository = new FakeConversionLeadRepository();
        await StoredRequestAsync(repository, "+380 67 000 00 01", "Київ");
        await StoredRequestAsync(repository, "+380 67 000 00 02", "київ");
        await StoredRequestAsync(repository, "+380 67 000 00 03", "Львів");
        var stale = ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Давня", "+380 67 000 00 04", "Одеса", null, Now.AddDays(-91));
        await repository.AddAsync(stale, CancellationToken.None);

        var cities = await new GetConversionLeadCitiesQueryHandler(repository)
            .HandleAsync(new GetConversionLeadCitiesQuery(Now.AddDays(1)), CancellationToken.None);

        Assert.Equal(2, cities.Count);
        Assert.Equal(2, cities[0].Applications);
        Assert.Equal("Львів", cities[1].City);
    }
}
