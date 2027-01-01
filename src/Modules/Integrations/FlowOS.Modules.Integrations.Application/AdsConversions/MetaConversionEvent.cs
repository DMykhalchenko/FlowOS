// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>
/// All that is told to Meta (DEC-456, rule 4). A new field here is a new fact about a person leaving FlowOS: rule 5 names what never does.
/// A class, not a record: a record would print the click mark in its ToString.
/// </summary>
public sealed class MetaConversionEvent
{
    public const string Schedule = "Schedule";
    public const string Purchase = "Purchase";

    public required string Name { get; init; }
    public required Guid Id { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string PageAddress { get; init; }
    public required string ClickMark { get; init; }
    public required string? UserAgent { get; init; }

    /// <summary>In hryvnias; only a purchase has it.</summary>
    public required decimal? Value { get; init; }
}

public enum MetaSendOutcome
{
    Accepted,

    // Meta answered and did not take the event: the token, the dataset or the event itself. Sending it again changes nothing.
    Refused,

    Unreachable,
}
