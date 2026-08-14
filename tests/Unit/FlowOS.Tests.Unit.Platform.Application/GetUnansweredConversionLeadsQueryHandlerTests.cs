using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class GetUnansweredConversionLeadsQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsOnlyUnansweredLeads_OldestFirst()
    {
        var repository = new FakeConversionLeadRepository();
        var older = ConversionLead.Capture(
            "Older", "older@example.com", "Lviv", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var newer = ConversionLead.Capture(
            "Newer", "newer@example.com", "Kyiv", "Yoga", null, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var answered = ConversionLead.Capture(
            "Answered", "answered@example.com", "Odesa", null, null, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero));
        answered.Answer("danylo@example.com", DateTimeOffset.UtcNow);

        await repository.AddAsync(newer, CancellationToken.None);
        await repository.AddAsync(older, CancellationToken.None);
        await repository.AddAsync(answered, CancellationToken.None);

        var handler = new GetUnansweredConversionLeadsQueryHandler(repository);

        var result = await handler.HandleAsync(new GetUnansweredConversionLeadsQuery(), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(older.Id.Value, result[0].Id);
        Assert.Equal(newer.Id.Value, result[1].Id);
        Assert.Equal("Yoga", result[1].Discipline);
    }
}
