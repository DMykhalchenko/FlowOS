// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellPendingSignInStoreTests
{
    [Fact]
    public void WhatWasWritten_SurvivesAnotherInstanceOverTheSameStore()
    {
        var values = new DictionaryStore();
        new ShellPendingSignInStore(values).Write(new PendingSignIn("state-1", "verifier-1"));

        Assert.Equal(new PendingSignIn("state-1", "verifier-1"), new ShellPendingSignInStore(values).Read());
    }

    [Fact]
    public void Clear_LeavesNothingWaiting()
    {
        var store = new ShellPendingSignInStore(new DictionaryStore());
        store.Write(new PendingSignIn("s", "v"));

        store.Clear();

        Assert.Null(store.Read());
    }

    [Fact]
    public void HalfOfAPair_IsNotASignInWaiting()
    {
        var values = new DictionaryStore();
        values.Set("flowos.signin.state", "state-only");

        Assert.Null(new ShellPendingSignInStore(values).Read());
    }

    [Fact]
    public void TheDeviceId_IsMadeOnce_AndTheSameAfterwards()
    {
        var values = new DictionaryStore();

        var first = ShellDeviceId.GetOrCreate(values);

        Assert.NotEmpty(first);
        Assert.Equal(first, ShellDeviceId.GetOrCreate(values));
        Assert.NotEqual(first, ShellDeviceId.GetOrCreate(new DictionaryStore()));
    }
}
