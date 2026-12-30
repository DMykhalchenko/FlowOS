// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// The theme the person picked on their card (#13842), kept on the device. The card's key has two states and no «as the system»: picking what the system shows is
// therefore going back to it, and nothing is kept, or one press would tie the app to a theme for good.
internal sealed class ShellThemeChoice(IShellKeyValueStore store)
{
    public const string Light = "light";
    public const string Dark = "dark";

    private const string Key = "flowos.theme";

    // Null: the app follows the system.
    public string? Chosen => store.Get(Key) is Light or Dark ? store.Get(Key) : null;

    public void Choose(string theme, string system)
    {
        if (theme is not (Light or Dark))
            return;

        if (theme == system)
            store.Remove(Key);
        else
            store.Set(Key, theme);
    }
}
