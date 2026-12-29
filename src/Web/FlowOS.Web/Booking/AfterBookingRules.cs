// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Web.Booking;

// D52-X109 (#13771) — the rules of «Зберегти на наступний раз?», apart from where the facts come from.
internal static class AfterBookingRules
{
    public static IReadOnlyList<AfterBookingRow> Missing(AfterBookingFacts facts)
    {
        // Nothing is offered after a confidential class (D52-K24), and nothing about a class the person leads.
        if (facts.Confidential || facts.Teacher?.Id == facts.ActorId || facts.OwnedByActor)
            return [];

        // «The first booking» is the first with this teacher or in this space, not the first ever.
        var newTeacher = facts.Teacher is not null && !facts.BookedWithTeacher;
        var newSpace = facts.Space is not null && !facts.BookedInSpace;
        if (!newTeacher && !newSpace)
            return [];

        var rows = new List<AfterBookingRow>();

        // A full list takes no more; the favourites are asked about all the same.
        var room = DisciplineSelectionLimit.Max - facts.Studied.Count;
        rows.AddRange(facts.Disciplines
            .Where(d => !facts.Studied.Contains(d.Key, StringComparer.OrdinalIgnoreCase))
            .Select(d => new AfterBookingRow(AfterBookingRowKind.Discipline, d.Key, DisciplineId(d.Key), d.Name))
            .Take(Math.Max(0, room)));

        if (facts.Teacher is { } teacher && !facts.FollowsTeacher)
            rows.Add(new AfterBookingRow(AfterBookingRowKind.Teacher, teacher.Id.ToString("N"), teacher.Id, teacher.Name));

        if (facts.Space is { } space && !facts.FollowsSpace)
            rows.Add(new AfterBookingRow(AfterBookingRowKind.Space, space.Id.ToString("N"), space.Id, space.Name));

        return [.. rows.Where(r => !facts.Asked.Contains((r.Kind, r.Id)))];
    }

    // The answer is kept beside the other closed prompts, which tell their subject by an id: a discipline gets one from its key.
    public static Guid DisciplineId(string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant())).AsSpan(0, 16));
}
