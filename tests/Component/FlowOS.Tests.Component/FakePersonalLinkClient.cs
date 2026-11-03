using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #9046 layer 3 — a personal-link client holding at most one booking, found by one token.
internal sealed class FakePersonalLinkClient : IBookingPersonalLinkClient
{
    private readonly string? _token;
    private readonly PersonalLinkBooking? _booking;
    private readonly CancelOutcome _cancelOutcome;

    public FakePersonalLinkClient(string? token = null, PersonalLinkBooking? booking = null, CancelOutcome cancelOutcome = CancelOutcome.Cancelled)
    {
        _token = token;
        _booking = booking;
        _cancelOutcome = cancelOutcome;
    }

    public List<string> Cancelled { get; } = [];

    public Task<string> IssueAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
        => Task.FromResult(_token ?? "issued-token");

    public List<string> ReturnKeysIssuedFor { get; } = [];

    public Task<string> IssueReturnKeyAsync(string token, CancellationToken cancellationToken)
    {
        ReturnKeysIssuedFor.Add(token);
        return Task.FromResult("return-key-1");
    }

    public Task<string?> ExchangeReturnKeyAsync(string key, CancellationToken cancellationToken)
        => Task.FromResult<string?>(key == "return-key-1" ? _token : null);

    public Task<PersonalLinkBooking?> FindAsync(string token, CancellationToken cancellationToken)
        => Task.FromResult(token == _token ? _booking : null);

    public Task<CancelOutcome> CancelAsync(string token, string reasonCode, CancellationToken cancellationToken)
    {
        Cancelled.Add($"{token}:{reasonCode}");
        return Task.FromResult(token == _token ? _cancelOutcome : CancelOutcome.Failed);
    }
}
