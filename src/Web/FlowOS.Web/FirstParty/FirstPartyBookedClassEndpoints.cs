// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.FirstParty;

// #14101 — what the person does with a class they have booked: the note for its leader and the move to another class. The booking is found by the token's person and the class, so no booking id is taken
// from the caller, and a class they hold no booking of answers as one that does not exist.
internal static class FirstPartyBookedClassEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapPut("/api/me/classes/{slotId:guid}/booking/note", SetNoteAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/classes/{slotId:guid}/booking/move", ListMoveTargetsAsync).AllowAnonymous();
        app.MapPost("/api/me/classes/{slotId:guid}/booking/move", MoveAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> SetNoteAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IBookedClassClient booked, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        if (await ReadAsync<NoteRequest>(http) is not { Note: { } note } || note.Trim().Length > FlowOS.Modules.Booking.Domain.Entities.Booking.MaxStudentNoteLength)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await booked.SetNoteAsync(caller.ActorId, slotId, note, http.RequestAborted)
            ? Results.NoContent()
            : FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ListMoveTargetsAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IBookedClassClient booked, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await booked.GetMoveTargetsAsync(caller.ActorId, slotId, http.RequestAborted), FirstPartyJson.Options);
    }

    // The outcome is the answer, also when nothing moved: each one is said to the person in its own words.
    private static async Task<IResult> MoveAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IBookedClassClient booked, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        // Not stopped with the request: the new seat is taken first, and a move left between the two would leave the person with both.
        return await ReadAsync<MoveRequest>(http) is { ToSlotId: { } to }
            ? Results.Json(new { outcome = await booked.MoveAsync(caller.ActorId, slotId, to, CancellationToken.None) }, FirstPartyJson.Options)
            : FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);
    }

    private static async Task<T?> ReadAsync<T>(HttpContext http) where T : class
    {
        try
        {
            return await http.Request.ReadFromJsonAsync<T>(FirstPartyJson.Options, http.RequestAborted);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private sealed record NoteRequest(string? Note);

    private sealed record MoveRequest(Guid? ToSlotId);
}
