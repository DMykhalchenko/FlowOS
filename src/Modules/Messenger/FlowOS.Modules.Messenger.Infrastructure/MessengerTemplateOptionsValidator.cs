// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Application.Registry;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

// #3864 — a misconfigured template must stop the app at startup, not one notification at a time.
//
// Missing copy is invisible until a real person is owed a real message: MessengerTemplateRegistry resolves
// exact locale → language → "en", so a catalogue with no "en" entry has no floor to fall back to and returns
// null for any locale it does not name explicitly.
//
// An EMPTY catalogue is deliberately valid: most environments do not use Messenger at all, and failing
// their startup over an unused channel would be the validator causing the outage it exists to prevent.
internal sealed class MessengerTemplateOptionsValidator : IValidateOptions<MessengerTemplateOptions>
{
    public ValidateOptionsResult Validate(string? name, MessengerTemplateOptions options)
    {
        var failures = new List<string>();

        foreach (var (key, template) in options.Templates)
        {
            if (!template.Text.ContainsKey("en"))
            {
                failures.Add(
                    $"Messenger:Templates:{key}:Text has no 'en' entry. It is the last step of the locale fallback "
                    + "chain, so without it any locale the template does not name explicitly resolves to nothing.");
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
