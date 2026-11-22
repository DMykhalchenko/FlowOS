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

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves what it needs from a fresh DI child scope.
public sealed class BookingContactClient : IBookingContactClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _release;

    public BookingContactClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate release)
    {
        _scopeFactory = scopeFactory;
        _release = release;
    }

    public async Task<BookingContactLine> GetAsync(PlatformActorId actor, string? spaceName, string? teacherName, CancellationToken cancellationToken)
    {
        if (!_release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing))
            return BookingContactLine.None;

        var space = string.IsNullOrWhiteSpace(spaceName) ? null : spaceName.Trim();
        var teacher = string.IsNullOrWhiteSpace(teacherName) ? null : teacherName.Trim();
        if (space is null && teacher is null)
            return BookingContactLine.None;

        await using var scope = _scopeFactory.CreateAsyncScope();

        // The one switch reads ON while either flag is on (as ContactSharingClient); a person with no profile yet has the default, which is on.
        var profile = await scope.ServiceProvider.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(actor), cancellationToken).ConfigureAwait(false);
        var shared = profile is null || profile.ShareContactPhone || profile.ShareContactPhoneWithSpaces;
        if (!shared)
            return BookingContactLine.None;

        var account = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(actor.Value.ToString()).ConfigureAwait(false);
        return new BookingContactLine(true, space, teacher, AskPhone: string.IsNullOrWhiteSpace(account?.PhoneNumber));
    }

    // «Зберігається в акаунт» (owner 22.11): the contact phone only — never the sign-in key (DEC-116), never the security stamp. The number is NOT confirmed (nothing proved it) and counts as
    // «побачать» all the same: the person typed it for exactly this. A number that is already another account's key is refused; that account is not touched (DEC-365).
    public async Task<BookingPhoneSave> SavePhoneAsync(PlatformActorId actor, string typed, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(typed, out var key))
            return BookingPhoneSave.Invalid;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var other = await users.FindByNameAsync(key.Value).ConfigureAwait(false);
        if (other is not null && other.Id != actor.Value)
            return BookingPhoneSave.Taken;

        var account = await users.FindByIdAsync(actor.Value.ToString()).ConfigureAwait(false);
        if (account is null || !string.IsNullOrWhiteSpace(account.PhoneNumber))
            return BookingPhoneSave.Saved;

        account.PhoneNumber = key.Value;
        account.PhoneNumberConfirmed = false;
        var result = await users.UpdateAsync(account).ConfigureAwait(false);
        return result.Succeeded ? BookingPhoneSave.Saved : BookingPhoneSave.Invalid;
    }
}
