using FlowOS.Modules.Platform.Infrastructure.Identity;
using NSubstitute;
using OpenIddict.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-295 item 2 (#7539): the refresh tokens and authorizations of exactly this subject are revoked, and no other.
public sealed class OtherSessionsRevokerTests
{
    [Fact]
    public async Task Revoke_EndsTheTokensAndAuthorizationsOfThatSubjectOnly()
    {
        var authorizations = Substitute.For<IOpenIddictAuthorizationManager>();
        var tokens = Substitute.For<IOpenIddictTokenManager>();
        var userId = Guid.NewGuid();

        await new OtherSessionsRevoker(authorizations, tokens).RevokeAsync(userId);

        await tokens.Received(1).RevokeBySubjectAsync(userId.ToString(), Arg.Any<CancellationToken>());
        await authorizations.Received(1).RevokeBySubjectAsync(userId.ToString(), Arg.Any<CancellationToken>());
        await tokens.DidNotReceive().RevokeBySubjectAsync(Arg.Is<string>(s => s != userId.ToString()), Arg.Any<CancellationToken>());
    }
}
