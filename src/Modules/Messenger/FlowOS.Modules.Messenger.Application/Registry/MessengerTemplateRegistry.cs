// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Messenger.Application.Registry;

// Takes the resolved dictionary directly rather than IOptions<T> — the Options binding machinery is
// wired in Infrastructure (MessengerInfrastructureExtensions), so this class, like the rest of
// Application, carries no dependency on Microsoft.Extensions.Options.
//
// Locale fallback mirrors TelegramMessageTemplateResolver (exact locale -> language -> "en"), since
// Messenger copy is FlowOS-owned, not provider-hosted (see IMessengerTemplateRegistry).
public sealed class MessengerTemplateRegistry : IMessengerTemplateRegistry
{
    // #3890 — only booking.host_notified reaches Messenger among the four "host" legs (the cancellation
    // and payment legs dispatch to Email + Telegram only). Every other key resolves exactly as before: no
    // entry here, no substitution attempted.
    private static readonly Dictionary<string, string[]> RequiredParameters = new(StringComparer.Ordinal)
    {
        ["booking.host_notified"] = ["Name", "ClassName"],
    };

    private readonly MessengerTemplateOptions _options;
    private readonly ILogger<MessengerTemplateRegistry> _logger;

    public MessengerTemplateRegistry(MessengerTemplateOptions options, ILogger<MessengerTemplateRegistry> logger)
    {
        _options = options;
        _logger = logger;
    }

    public MessengerTemplate? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null)
    {
        if (!_options.Templates.TryGetValue(templateKey, out var definition))
            return null;

        var text = definition.Text.TryGetValue(locale, out var exact)
            ? exact
            : definition.Text.TryGetValue(locale.Split('-')[0], out var byLang)
                ? byLang
                : definition.Text.TryGetValue("en", out var fallback) ? fallback : null;

        if (text is null)
            return null;

        return new MessengerTemplate(ApplyParameters(templateKey, text, definition, locale, parameters), definition.MessageTag);
    }

    private string ApplyParameters(
        string templateKey, string staticText, MessengerTemplateDefinitionOptions definition, string locale,
        IReadOnlyDictionary<string, string>? parameters)
    {
        if (!RequiredParameters.TryGetValue(templateKey, out var required))
            return staticText;

        var missing = required.Where(key => parameters is null || !parameters.ContainsKey(key)).ToArray();
        if (missing.Length > 0)
        {
            _logger.LogWarning(
                "Messenger template {TemplateKey} requires parameters [{Required}] but is missing [{Missing}]; " +
                "sending the static text instead.",
                templateKey, string.Join(",", required), string.Join(",", missing));
            return staticText;
        }

        var text = definition.ParameterizedText.TryGetValue(locale, out var exact)
            ? exact
            : definition.ParameterizedText.TryGetValue(locale.Split('-')[0], out var byLang)
                ? byLang
                : definition.ParameterizedText.TryGetValue("en", out var fallback) ? fallback : staticText;

        foreach (var key in required)
            text = text.Replace("{" + key + "}", parameters![key], StringComparison.Ordinal);

        return text;
    }
}
