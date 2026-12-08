// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>One open request nobody in particular was asked for, as the public «Попит» counts it (#12147 layer 14). The student's id never leaves the handler.</summary>
public sealed record OpenSeekRow(
    Guid Student, string Discipline, SessionFormat Format, string? City, string? District, SeekDays Days, PartsOfDay Parts, TimeOnly? Time, SeekLevel? Level,
    DateTimeOffset RequestedAtUtc = default);

public interface IPublicDemandReader
{
    Task<IReadOnlyList<OpenSeekRow>> GetOpenAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>The city of the student's own latest request that named one, or null.</summary>
    Task<string?> GetLatestCityOfAsync(Guid student, CancellationToken cancellationToken);
}
