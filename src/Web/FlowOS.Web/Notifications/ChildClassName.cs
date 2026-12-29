// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// #13694 — «Йога · Марко» in a letter and in the in-app list. A push names no other person (D22-P4), so the plain class name travels beside it
// and the push resolver puts it back.
internal static class ChildClassName
{
    internal const string PlainKey = "PlainClassName";

    public static IReadOnlyDictionary<string, string> Add(IReadOnlyDictionary<string, string> parameters, string? childName)
    {
        if (!parameters.TryGetValue("ClassName", out var className) || string.IsNullOrWhiteSpace(childName))
            return parameters;

        return new Dictionary<string, string>(parameters) { ["ClassName"] = $"{className} · {childName}", [PlainKey] = className };
    }

    public static IReadOnlyDictionary<string, string> WithoutChild(IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue(PlainKey, out var plain))
            return parameters;

        var copy = new Dictionary<string, string>(parameters) { ["ClassName"] = plain };
        copy.Remove(PlainKey);
        return copy;
    }
}
