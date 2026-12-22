// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Student;

// D52-V2 (#11042, boards DetailContactLine / DetailContactPhone) — the line under a class a student is about to book: who will see their phone after «Записатися».
// Show is false when the flag is off, when the student switched the phone off in «Безпека» (D52-V2, owner 22.11: then there is no line at all), and when the class has neither a space
// nor a teacher to name. AskPhone is true when the account has no phone: the optional field «Телефон для простору».
public sealed record BookingContactLine(bool Show, string? SpaceName, string? TeacherName, bool AskPhone)
{
    public static readonly BookingContactLine None = new(false, null, null, false);
}

public enum BookingPhoneSave
{
    Saved = 0,
    Invalid = 1,
    // The number is already the sign-in key of another account (DEC-365): the field says so and the other account is never touched.
    Taken = 2,
}

public interface IBookingContactClient
{
    Task<BookingContactLine> GetAsync(PlatformActorId actor, string? spaceName, string? teacherName, CancellationToken cancellationToken);

    Task<BookingPhoneSave> SavePhoneAsync(PlatformActorId actor, string typed, CancellationToken cancellationToken);
}
