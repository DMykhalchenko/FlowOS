// SPDX-License-Identifier: Apache-2.0
using OpenIddict.Abstractions;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// DEC-295 item 2 / D33-S2 (#7539). The cookie sessions fall out by the security stamp; what the stamp cannot reach is a
// refresh token an OpenIddict client holds. The person's own cookie session holds none of them, so revoking every
// authorization and token of the subject ends the other devices' refresh and leaves this session untouched.
public interface IOtherSessionsRevoker
{
    Task RevokeAsync(Guid userId, CancellationToken ct = default);
}

public sealed class OtherSessionsRevoker(
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens) : IOtherSessionsRevoker
{
    public async Task RevokeAsync(Guid userId, CancellationToken ct = default)
    {
        var subject = userId.ToString();
        await tokens.RevokeBySubjectAsync(subject, ct);
        await authorizations.RevokeBySubjectAsync(subject, ct);
    }
}
