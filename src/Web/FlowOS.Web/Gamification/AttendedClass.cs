// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

/// <summary>A sealed class as Gamification counts it (#7398): the owner of its slot, when it was held, and its present Students as that owner's subjects.</summary>
public sealed record AttendedClass(RewardOwner Owner, Guid OccurrenceId, DateTimeOffset AttendedAt, IReadOnlyList<GamificationSubject> Present);
