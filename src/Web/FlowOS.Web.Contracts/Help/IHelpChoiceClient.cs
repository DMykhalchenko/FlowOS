// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Help;

/// <summary>A class an action of «Чим допомогти?» leads to.</summary>
public sealed record HelpClass(Guid SlotId, string Title, DateTimeOffset StartUtc);

/// <summary>What «Чим допомогти?» knows of the person (D52-K25). An action without data is not offered, so each class may be absent.</summary>
/// <param name="Again">The next class to book after the last one, for «Записатися знову».</param>
/// <param name="Next">The nearest class already booked, for «Моє наступне заняття».</param>
/// <param name="HasClasses">False for a person who has never booked: the one action is then «Знайти заняття».</param>
/// <param name="Playful">False when a discipline of the person is sensitive or unknown: the mark then has no face (DEC-452).</param>
public sealed record HelpChoice(HelpClass? Again, HelpClass? Next, bool HasClasses, bool Playful);

public interface IHelpChoiceClient
{
    Task<HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
