// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// The substitutions a template may carry (D24-C3): a token <c>{{key}}</c> in its body that the screen fills from the context it is used
/// in — the person written to, the space written for, the class a thread is about. The keys are language-neutral and fixed here; what
/// each stands for in words (and how a time is written) is the screen's. A token outside this list is refused when the template is
/// saved, not discovered when somebody sends it.
/// </summary>
public static class TemplateSubstitution
{
    /// <summary>The name of the person the message is written to.</summary>
    public const string Name = "name";

    /// <summary>The name of the space the message is written for.</summary>
    public const string Space = "space";

    /// <summary>The title of the class the thread is about.</summary>
    public const string Class = "class";

    /// <summary>When that class starts, in the studio's clock.</summary>
    public const string Time = "time";

    public static IReadOnlyList<string> All { get; } = [Name, Space, Class, Time];

    public static bool IsKnown(string key) => All.Contains(key, StringComparer.Ordinal);
}
