// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

// What the app is told. A refused grant has one answer whatever was wrong with it.
public sealed record ApiTokenOutcome(ApiTokenPair? Pair, bool ClientRefused)
{
    public static ApiTokenOutcome Issued(ApiTokenPair pair) => new(pair, false);
    public static ApiTokenOutcome InvalidClient { get; } = new(null, true);
    public static ApiTokenOutcome InvalidGrant { get; } = new(null, false);
}
