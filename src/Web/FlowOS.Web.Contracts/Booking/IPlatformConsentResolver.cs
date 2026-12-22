// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

/// <summary>
/// DEC-281 / D28-B3 — what a guest agrees to by booking: the PUBLISHED versions of the platform terms and of the privacy policy, with the time and the door. Lives in the composition root
/// because it is the only layer that sees both ContentHub (the documents) and Booking (the record), which do not reference each other (same shape as <c>AcceptedTermsResolver</c>).
/// Answers null when either document has no published edition: nothing is in force to be accepted, and a record naming a version that does not exist would be a false claim.
/// </summary>
public interface IPlatformConsentResolver
{
    Task<ConsentRecord?> ResolveAsync(ConsentChannel channel, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}
