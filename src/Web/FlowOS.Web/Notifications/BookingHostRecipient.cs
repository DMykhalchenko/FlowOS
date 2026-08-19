// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Notifications;

/// <summary>
/// Who a booking notification about a slot goes to, AND which branch of
/// <see cref="BookingHostRecipientResolver"/> produced them (#4139).
/// </summary>
/// <remarks>
/// The actor id alone was not enough. It answers "who", and the destination question is "where does this
/// person see the thing I am telling them about" — which only the resolver's own branch can answer, and
/// which nothing downstream can recover from an actor id (an actor is not labelled instructor-or-host; the
/// same person can be both, in different studios). Returning the branch is why the destination can be
/// decided at dispatch instead of guessed later from a template key that never carried it.
/// </remarks>
public readonly record struct BookingHostRecipient(PlatformActorId ActorId, BookingHostRecipientKind Kind);
