// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;

namespace FlowOS.Tests.Device.Android;

[TestClass]
public sealed class PreferencesTests
{
    private readonly PreferencesKeyValueStore _store = new();

    [TestInitialize]
    [TestCleanup]
    public void Clear() => Preferences.Default.Clear();

    [TestMethod]
    public void AValue_IsReadBack_Replaced_AndRemoved()
    {
        Assert.IsNull(_store.Get("theme"));

        _store.Set("theme", "light");
        _store.Set("theme", "темна");
        Assert.AreEqual("темна", new PreferencesKeyValueStore().Get("theme"));

        _store.Remove("theme");
        Assert.IsNull(_store.Get("theme"));
    }

    [TestMethod]
    public void TheIdOfTheInstall_IsMadeOnce()
    {
        var first = ShellDeviceId.GetOrCreate(_store);

        Assert.AreEqual(32, first.Length);
        Assert.AreEqual(first, ShellDeviceId.GetOrCreate(new PreferencesKeyValueStore()));
    }
}
