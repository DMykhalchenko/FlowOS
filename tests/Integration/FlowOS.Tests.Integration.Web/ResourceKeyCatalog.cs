// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;

namespace FlowOS.Tests.Integration.Web;

// The name of every resource key in every *.resx of the repository, read from the files when the test starts. A rendered
// page that prints one of these names printed a key instead of its value: that is the EXACT detector, with no false
// positives — a visitor's text is never, by accident, a key name.
internal sealed class ResourceKeyCatalog
{
    private readonly HashSet<string> _names;

    public ResourceKeyCatalog(IEnumerable<string> names) => _names = new HashSet<string>(names, StringComparer.Ordinal);

    public int Count => _names.Count;

    public bool Contains(string token) => _names.Contains(token);

    // The names that are one ordinary capitalised word («Save»). The exact detector would flag a page that prints that word
    // as TEXT, so there must be none — a test asserts it, and says which key the day one is added.
    public IReadOnlyList<string> SingleWordNames() =>
        [.. _names.Where(n => n.Length > 1 && char.IsUpper(n[0]) && n.Skip(1).All(char.IsLower)).Order(StringComparer.Ordinal)];

    public static ResourceKeyCatalog LoadFromRepository()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Web")))
            root = root.Parent;
        if (root is null)
            throw new InvalidOperationException("The repository root (the folder holding src/Web) was not found above " + AppContext.BaseDirectory);

        var names = Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.resx", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(path => XDocument.Load(path).Descendants("data").Select(d => d.Attribute("name")?.Value))
            .OfType<string>();
        return new ResourceKeyCatalog(names);
    }
}
