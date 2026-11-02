// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Booking.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Booking.Infrastructure;

// DEC-394 (#9279) — THE THING THAT MOVES THE CLOCK for a teacher's invitation. An invitation whose deadline has passed holds a seat of the class and shows the
// student an item nobody can answer any more; nothing but time ends it, so a sweep does. A tick is one indexed query (ix_bookings_open_invitations_due) that
// returns nothing almost every time.
internal sealed class BookingInvitationExpiryWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BookingInvitationExpiryWorker> _logger;

    public BookingInvitationExpiryWorker(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<BookingInvitationExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var lapsed = await scope.ServiceProvider.GetRequiredService<ExpireBookingInvitationsHandler>()
            .HandleAsync(new ExpireBookingInvitationsCommand(), cancellationToken).ConfigureAwait(false);

        if (lapsed > 0)
            _logger.LogInformation("Lapsed {Count} unanswered booking invitation(s).", lapsed);
    }
}
