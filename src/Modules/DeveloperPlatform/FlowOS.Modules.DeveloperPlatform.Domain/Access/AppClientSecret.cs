// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

// One of an app's client secrets (ADR-0028 §4). Owned by the registration: it is issued and retired only through it.
public sealed class AppClientSecret
{
    public AppClientSecretId Id { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public string Hash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? RetiredAt { get; private set; }

    private AppClientSecret() { }

    internal AppClientSecret(AppRegistrationId appId, string hash, DateTimeOffset now)
    {
        Id = AppClientSecretId.New();
        AppId = appId;
        Hash = hash;
        CreatedAt = now;
    }

    internal void Retire(DateTimeOffset now) => RetiredAt ??= now;
}
