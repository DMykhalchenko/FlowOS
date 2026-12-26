// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Integration.Web;

// Stands for published editions 3 (terms) and 2 (privacy), so a test can tell them apart, in a host with no ContentHub database. Off = no edition is published.
internal sealed class EditionsInForce : IPlatformConsentResolver
{
    public bool Published { get; set; } = true;

    public Task<ConsentRecord?> ResolveAsync(ConsentChannel channel, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<ConsentRecord?>(Published ? new(3, 2, nowUtc, channel) : null);
}
