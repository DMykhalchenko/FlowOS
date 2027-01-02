// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

/// <summary>What «Запит на заняття» of a space sends (boards SpacePropose, DeskSpacePropose).</summary>
/// <param name="Whom">The key of the teacher among <see cref="SessionRequestRecipient"/>.</param>
/// <param name="When">«Коли» in words, where the request is not asked by days and parts of the day.</param>
public sealed record SpaceRequestDraft(
    Guid Whom, string? What, SessionRequestFormat? Format, SeekDays Days = SeekDays.None, PartsOfDay Parts = PartsOfDay.None, string? When = null, string? Words = null);
