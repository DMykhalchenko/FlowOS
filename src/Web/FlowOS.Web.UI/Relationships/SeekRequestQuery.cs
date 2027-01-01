// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>The address of the «Шукаю» form for a page outside this library (the app): where it is, and the choice its query carries.</summary>
public static class SeekRequestQuery
{
    public static string PathOf(SeekTargetKind kind, string slug) => SeekRoutes.PathOf(kind, slug);

    public static SeekRequestDraft Read(string? discipline, string? format, string? days, string? parts, string? level, string? city, string? district) =>
        SeekFormState.FromQuery(discipline, format, days, parts, level, city, district).ToDraft();
}
