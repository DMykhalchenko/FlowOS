using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class PlatformAdminLookupAuditTests
{
    [Fact]
    public void Record_RefusesAnAnonymousOperator()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PlatformAdminLookupAudit.Record(" ", PlatformAdminLookupKind.Phone, [], DateTimeOffset.UtcNow));

        Assert.Equal("platform.lookup_audit_operator_required", ex.Message);
    }

    [Fact]
    public async Task Purge_DeletesByTheTwelveMonthCutoff_NotAnyOtherPeriod()
    {
        var repository = new CutoffRecordingRepository();
        var now = new DateTimeOffset(2026, 9, 21, 0, 0, 0, TimeSpan.Zero);

        await new PurgeExpiredPlatformAdminLookupsHandler(repository).HandleAsync(now, CancellationToken.None);

        Assert.Equal(now.AddDays(-730), repository.Cutoff);
        Assert.Equal(TimeSpan.FromDays(730), PlatformAdminLookupRetention.Period);
    }

    [Theory]
    [InlineData("+380671234521", "+380 •• ••• 45 21")]
    [InlineData("+15551234567", "•••• 4567")]
    [InlineData("12", "••••")]
    public void Phone_ShowsOnlyTheLastFourDigits(string canonical, string expected)
        => Assert.Equal(expected, PhoneMask.Phone(canonical));

    [Fact]
    public void Phone_NeverContainsTheMiddleOfTheNumber()
        => Assert.DoesNotContain("6712", PhoneMask.Phone("+380671234521"));

    [Fact]
    public void TelegramId_ShowsOnlyTheLastFourDigits()
        => Assert.Equal("tg …4821", PhoneMask.TelegramId(123454821));

    private sealed class CutoffRecordingRepository : IPlatformAdminLookupAuditRepository
    {
        public DateTimeOffset? Cutoff { get; private set; }

        public Task AddAsync(PlatformAdminLookupAudit audit, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            Cutoff = cutoff;
            return Task.FromResult(0);
        }
    }
}
