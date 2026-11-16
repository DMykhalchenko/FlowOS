using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class ResolveConversionLeadHandlerTests
{
    [Fact]
    public async Task Handle_Answered_MarksLeadAnswered()
    {
        var repository = new FakeConversionLeadRepository();
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, DateTimeOffset.UtcNow);
        await repository.AddAsync(lead, CancellationToken.None);
        var handler = new ResolveConversionLeadHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ResolveConversionLeadCommand(lead.Id, Answered: true, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(ConversionLeadStatus.Answered, lead.Status);
        Assert.Equal(TestOperator.Context.Actor, lead.ResolvedBy);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_Dismissed_MarksLeadDismissed()
    {
        var repository = new FakeConversionLeadRepository();
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, DateTimeOffset.UtcNow);
        await repository.AddAsync(lead, CancellationToken.None);
        var handler = new ResolveConversionLeadHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ResolveConversionLeadCommand(lead.Id, Answered: false, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(ConversionLeadStatus.Dismissed, lead.Status);
    }

    [Fact]
    public async Task Handle_Throws_WhenLeadNotFound()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new ResolveConversionLeadHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ResolveConversionLeadCommand(ConversionLeadId.New(), Answered: true, TestOperator.Context, "a reason for the audit"),
            CancellationToken.None));

        Assert.Equal("conversion.lead_not_found", ex.Message);
    }
}
