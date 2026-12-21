// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>What the device knows about the push ask: whether it can still be asked, and when the person last said «Не зараз». Per device, because push is.</summary>
public interface IPushAskDeviceState
{
    /// <summary>The push state (<c>default</c>, <c>ios-tab</c>, …) and the last refusal; <c>null</c> when the device cannot be read, which is not asked.</summary>
    Task<PushAskDeviceReading?> ReadAsync();

    Task RecordDeclineAsync();
}

public sealed record PushAskDeviceReading(string PushState, DateTimeOffset? DeclinedAt);
