// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Web.Scheduling;

// #7415 — the three formats of the board's «Формат» row. They are not SessionFormat (Individual/Group): the request sheet's
// «У залі / Онлайн / Байдуже» is a venue preference and travels in the note (owner, #7415).
public enum SessionRequestFormat
{
    Hall,
    Online,
    Any,
}

public sealed record SessionRequestRecipient(Guid ActorId, string Name);

// #7415 — what the Web layer composes from the sheet's fields before it hands them to RequestSessionInterestCommand, which has
// no «Що» / «Коли зручно» of its own. Pure, so the shape of the note is tested without a circuit.
public static class SessionRequestComposer
{
    // The teachers a student can address from a space's page: the studio's own and those renting a hall, only those with a
    // FlowOS account (a request is addressed to a PlatformActorId), each once.
    public static IReadOnlyList<SessionRequestRecipient> Recipients(StudioPublicHome home) =>
        [.. home.Teachers
            .Concat(home.RentingTeachersOrEmpty)
            .Where(t => t.LinkedActorId is not null)
            .GroupBy(t => t.LinkedActorId!.Value)
            .Select(g => new SessionRequestRecipient(g.Key, g.First().DisplayName))];

    // «Що · Коли зручно · Формат», cut to the aggregate's own limit so a long answer is shortened here, not refused there.
    public static string Note(string? what, string? when, string format)
    {
        var parts = new[] { what, when, format }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim());
        var note = string.Join(" · ", parts);
        return note.Length <= SessionInterestRequest.MaxNoteLength ? note : note[..SessionInterestRequest.MaxNoteLength];
    }

    // The window is a required, future, unique-per-pair instant; the sheet does not ask for one (its «Коли зручно» is a
    // sentence), so it is the next day's 09:00 in the studio's clock — stable within a day, which is what makes a second
    // identical send a typed duplicate (INV-REL-008).
    public static DateTimeOffset Window(StudioTime time) => time.FromWallClock(time.Today.AddDays(1).AddHours(9));
}
