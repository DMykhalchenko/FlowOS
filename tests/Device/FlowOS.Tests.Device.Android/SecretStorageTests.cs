// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using Java.Security;

namespace FlowOS.Tests.Device.Android;

// What the unit tests of the shell cannot say, because they put a dictionary in place of the device: that the tokens really survive in the Android Keystore's storage, and that a lost key
// leaves the person signed out instead of stuck (ADR-0032).
[TestClass]
public sealed class SecretStorageTests
{
    private const string Key = "device-test";

    private static readonly FirstPartyTokens Tokens = new(new string('a', 4096), "refresh-ї", new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));

    private readonly SecureStorageSecretStore _secrets = new();

    [TestCleanup]
    public void Clear() => SecureStorage.Default.RemoveAll();

    [TestMethod]
    public async Task ASecret_IsReadBack_Replaced_AndRemoved()
    {
        Assert.IsNull(await _secrets.GetAsync(Key));

        await _secrets.SetAsync(Key, "перше");
        await _secrets.SetAsync(Key, "друге");
        Assert.AreEqual("друге", await _secrets.GetAsync(Key));

        _secrets.Remove(Key);
        Assert.IsNull(await _secrets.GetAsync(Key));
    }

    [TestMethod]
    public async Task ASecret_DoesNotLieInTheAppsFilesAsPlainText()
    {
        const string secret = "plain-text-marker-13";
        await _secrets.SetAsync(Key, secret);

        var files = Directory.GetFiles(Path.Combine(global::Android.App.Application.Context.DataDir!.AbsolutePath, "shared_prefs"));

        Assert.IsNotEmpty(files);
        foreach (var file in files)
            Assert.DoesNotContain(secret, await File.ReadAllTextAsync(file));
    }

    [TestMethod]
    public async Task TheTokens_AreReadByAnotherStore_AndGoneAfterTheSignOut()
    {
        await new ShellTokenStore(_secrets).WriteAsync(Tokens, CancellationToken.None);
        var next = new ShellTokenStore(new SecureStorageSecretStore());

        Assert.AreEqual(Tokens, await next.ReadAsync(CancellationToken.None));

        await next.ClearAsync(CancellationToken.None);
        Assert.IsNull(await new ShellTokenStore(_secrets).ReadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task AfterTheKeysAreLost_ThePersonIsSignedOut_AndCanSignInAgain()
    {
        var store = new ShellTokenStore(_secrets);
        await store.WriteAsync(Tokens, CancellationToken.None);

        var keys = KeyStore.GetInstance("AndroidKeyStore")!;
        keys.Load(null);
        var aliases = new List<string>();
        for (var all = keys.Aliases()!; all.HasMoreElements;)
            aliases.Add(all.NextElement()!.ToString()!);
        Assert.IsNotEmpty(aliases);
        aliases.ForEach(keys.DeleteEntry);

        Assert.IsNull(await store.ReadAsync(CancellationToken.None));

        await store.WriteAsync(Tokens, CancellationToken.None);
        Assert.AreEqual(Tokens, await store.ReadAsync(CancellationToken.None));
    }
}
