// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The read shape of a person's digest cadence (#2862). A person who never set one reads back Off.
public sealed record DigestPreferenceDto(DigestCadence Cadence)
{
    public static DigestPreferenceDto From(PlatformDigestPreference preference) => new(preference.Cadence);

    public static DigestPreferenceDto Default() => new(DigestCadence.Off);
}
