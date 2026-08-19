// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Auth;

public sealed class SocialAuthOptions
{
    public GoogleOptions? Google { get; init; }
    public FacebookOptions? Facebook { get; init; }

    public sealed class GoogleOptions
    {
        public string? ClientId { get; init; }
        public string? ClientSecret { get; init; }
    }

    public sealed class FacebookOptions
    {
        public string? AppId { get; init; }
        public string? AppSecret { get; init; }
    }
}
