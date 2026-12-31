// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <param name="Synced">The key lives in a keychain and outlives the device.</param>
public sealed record MyPasskey(DateTimeOffset AddedAt, bool Synced);
