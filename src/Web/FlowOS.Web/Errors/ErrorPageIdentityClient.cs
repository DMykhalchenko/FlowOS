// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Errors;

// Resolved per operation from a fresh scope (ADR-0014): an error page renders beside the shell on one circuit.
public sealed class ErrorPageIdentityClient : IErrorPageIdentityClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ErrorPageIdentityClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SignedInIdentity?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var user = await sp.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return null;

        // FlowOSUser holds no display name — it lives on the StudentProfile every account is provisioned with (#4375).
        var profile = await sp.GetRequiredService<IStudentClient>()
            .GetOwnProfileAsync(new PlatformActorId(userId), cancellationToken).ConfigureAwait(false);

        var avatarRef = await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
            .GetAsync(new PlatformActorId(userId), cancellationToken).ConfigureAwait(false);

        var phone = string.IsNullOrWhiteSpace(user.PhoneNumber) ? null : PhoneMask.Phone(user.PhoneNumber);
        var name = profile?.DisplayName;
        if (string.IsNullOrWhiteSpace(name) || IsOwnPhone(name, user.PhoneNumber))
            return phone is null ? null : new SignedInIdentity(phone, null, avatarRef);

        return new SignedInIdentity(name, phone, avatarRef);
    }

    // The phone sign-up path stores the whole number as the profile's display name until the person sets a real one
    // (AccountEndpoints, ActivateStudentFacetCommand) — printing it would show the number unmasked (#8645).
    private static bool IsOwnPhone(string name, string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber) || name.Any(c => !char.IsDigit(c) && c is not ('+' or ' ')))
            return false;

        return Digits(name) == Digits(phoneNumber);
    }

    private static string Digits(string value) => new([.. value.Where(char.IsDigit)]);
}
