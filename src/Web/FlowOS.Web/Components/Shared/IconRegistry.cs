// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.Json;

namespace FlowOS.Web.Components.Shared;

public sealed class IconRegistry : IIconRegistry
{
    private readonly IReadOnlyDictionary<string, SolarIcon> _icons;

    public IconRegistry()
    {
        _icons = Load();
    }

    public bool TryGet(string name, out SolarIcon icon) =>
        _icons.TryGetValue(name, out icon!);

    private static Dictionary<string, SolarIcon> Load()
    {
        var assembly = typeof(IconRegistry).Assembly;
        using var stream = assembly.GetManifestResourceStream("FlowOS.Web.solar-reference.json")
            ?? throw new InvalidOperationException(
                "Solar icon registry embedded resource 'FlowOS.Web.solar-reference.json' not found.");

        using var doc = JsonDocument.Parse(stream);
        var iconsElement = doc.RootElement.GetProperty("icons");

        var result = new Dictionary<string, SolarIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in iconsElement.EnumerateObject())
        {
            var viewBox = prop.Value.GetProperty("viewBox").GetString() ?? "0 0 24 24";
            var body = prop.Value.GetProperty("body").GetString() ?? string.Empty;
            result[prop.Name] = new SolarIcon(viewBox, body);
        }

        return result;
    }
}
