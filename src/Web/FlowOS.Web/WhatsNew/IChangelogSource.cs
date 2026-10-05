// SPDX-License-Identifier: Apache-2.0
using System.Reflection;

namespace FlowOS.Web.WhatsNew;

public interface IChangelogSource
{
    ChangelogLoadResult Load();
}

// The changelog files are embedded in the web image (FlowOS.Web.csproj), so /me/whats-new shows exactly what
// shipped in the running image and makes no GitHub call at runtime.
public sealed class EmbeddedChangelogSource(Assembly assembly) : IChangelogSource
{
    public const string ResourcePrefix = "FlowOS.Web.changelog.";

    public ChangelogLoadResult Load()
    {
        var releases = new List<ChangelogRelease>();
        var failed = new List<string>();

        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var window = name[ResourcePrefix.Length..^3];
            try
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                releases.Add(ChangelogParser.Parse(reader.ReadToEnd()));
            }
            catch (FormatException)
            {
                failed.Add(window);
            }
        }

        return new ChangelogLoadResult([.. releases.OrderByDescending(r => r.From)], failed);
    }
}
