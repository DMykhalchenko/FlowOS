// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7558, DEC-304 item 3, D28-B4 — whether a signed-in person is asked again at this booking: a newer edition of the platform terms or privacy policy is in
/// force than the newest one they agreed to (board <c>SpaceBookSignedInNewTerms</c>). What they agreed to is the newest of two acts: the edition in force when
/// their account was created (signing up is agreeing), and every <see cref="ConsentRecord"/> on their own bookings, in any space or on their own actor.
/// Lives in the composition root for the same reason as <see cref="PlatformConsentResolver"/>: it is the only layer that sees ContentHub, Booking, CRM and Identity.
/// </summary>
public interface IPlatformConsentStanding
{
    Task<bool> AsksAgainAsync(PlatformActorId person, CancellationToken cancellationToken);
}
