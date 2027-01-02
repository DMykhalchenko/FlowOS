// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

public sealed class MemoryPendingSignInStore : IPendingSignInStore
{
    private PendingSignIn? _pending;

    public PendingSignIn? Read() => _pending;

    public void Write(PendingSignIn pending) => _pending = pending;

    public void Clear() => _pending = null;

    public bool AsksWho { get; set; }
}
