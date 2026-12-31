// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

/// <summary>What «Створити» of «Мої запити» sends: a request to all teachers (D52-X63p). A discipline, a city and a district are the catalogues' keys.</summary>
public sealed record SeekRequestDraft(string? Discipline, SessionFormat? Format, SeekDays Days, PartsOfDay Parts, SeekLevel? Level, string? City, string? District);
